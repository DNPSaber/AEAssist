using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using Dalamud.Game.DutyState;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;
using ActionTarget = AEAssist4.CombatRoutine.Contracts.ActionTarget;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;
using ResolvedActionTargetKind = AEAssist4.Framework.MemApi.ResolvedActionTargetKind;

namespace AEAssist4.CombatRoutine.Tests;

// 自定义热键：职业技能列表、10 种释放对象解析、持久化和乱序恢复、冲突检测、不依赖 ACR 目录的调度器插槽执行。
[Collection(CombatLogCollection.Name)]
public sealed class CustomHotkeyTests
{
    private const ulong PlayerId = 1;
    private const ulong CurrentEnemyId = 10;
    private const ulong AllyTwoId = 20;
    private const ulong AllyThreeId = 30;
    private const ulong FocusId = 40;
    private const ulong MouseOverId = 50;
    private const ulong LastHostileId = 60;
    private const ulong LastPartyId = 70;

    [Fact]
    public void CustomHotkeyTargetResolverResolvesAllTargetKindsAndAreaLocations()
    {
        var frame = BuildSampleFrame();

        AssertTargetObject(frame, CustomHotkeyTargetKind.Self, 1, null, null, null, PlayerId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.CurrentTarget, 1, null, null, null, CurrentEnemyId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.TargetOfTarget, 1, null, null, null, AllyThreeId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.FocusTarget, 1, null, FocusId, null, FocusId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.MouseOver, 1, null, null, MouseOverId, MouseOverId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.LowestHpPartyMember, 1, null, null, null, AllyTwoId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.LastSelectedHostile, 1, null, null, null, LastHostileId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.LastSelectedPartyMember, 1, null, null, null, LastPartyId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.PartySlot, 2, null, null, null, AllyTwoId);
        AssertTargetObject(frame, CustomHotkeyTargetKind.PartySlot, 3, null, null, null, AllyThreeId);

        // 智能默认：仅自身、仅敌对、友方（当前是敌人时回退自己，当前是队友时选当前队友）、复活技能（选倒地队友）
        var selfOnly = new ActionTargetInfo(false, false, CanTargetSelf: true, CanTargetHostile: false, CanTargetParty: false, CanTargetAlly: false, CanTargetDead: false);
        AssertTargetObject(frame, CustomHotkeyTargetKind.Default, 1, selfOnly, null, null, PlayerId);

        var hostileOnly = new ActionTargetInfo(false, false, CanTargetSelf: false, CanTargetHostile: true, CanTargetParty: false, CanTargetAlly: false, CanTargetDead: false);
        AssertTargetObject(frame, CustomHotkeyTargetKind.Default, 1, hostileOnly, null, null, CurrentEnemyId);

        var friendlySupport = new ActionTargetInfo(false, false, CanTargetSelf: true, CanTargetHostile: false, CanTargetParty: true, CanTargetAlly: true, CanTargetDead: false);
        AssertTargetObject(frame, CustomHotkeyTargetKind.Default, 1, friendlySupport, null, null, PlayerId);

        var friendlyCurrentFrame = frame with { CurrentTarget = new(AllyThreeId) };
        AssertTargetObject(friendlyCurrentFrame, CustomHotkeyTargetKind.Default, 1, friendlySupport, null, null, AllyThreeId);

        var deadAlly = Entity(AllyThreeId, 300, CombatEntityCategory.PartyMember, isHostile: false, isDead: true, hp: 0, maxHp: 100_000, new Vector3(4, 0, 5));
        var deadParty = new PartyMemberSnapshot[]
        {
            new(1, PlayerId, JobId.WhiteMage, 100, 90_000, 100_000, 10_000, 10_000, false),
            new(2, AllyTwoId, JobId.Paladin, 100, 20_000, 100_000, 10_000, 10_000, false),
            new(3, AllyThreeId, JobId.Bard, 100, 0, 100_000, 10_000, 10_000, true),
        };
        var raiseFrame = frame with
        {
            Entities = new[]
            {
                Entity(PlayerId, 100, CombatEntityCategory.Friendly, false, false, 90_000, 100_000, new Vector3(1, 0, 1)),
                Entity(AllyTwoId, 200, CombatEntityCategory.PartyMember, false, false, 20_000, 100_000, new Vector3(2, 0, 3)),
                deadAlly,
            },
            Party = deadParty,
        };
        var raiseInfo = new ActionTargetInfo(true, false, CanTargetSelf: false, CanTargetHostile: false, CanTargetParty: true, CanTargetAlly: true, CanTargetDead: true);
        AssertTargetObject(raiseFrame, CustomHotkeyTargetKind.Default, 1, raiseInfo, null, null, AllyThreeId);
        AssertTargetObject(raiseFrame, CustomHotkeyTargetKind.LowestHpPartyMember, 1, raiseInfo, null, null, AllyThreeId);

        // 地面指向技能：返回目标所在坐标
        var areaInfo = new ActionTargetInfo(false, TargetArea: true, CanTargetSelf: true, CanTargetHostile: true, CanTargetParty: true, CanTargetAlly: true, CanTargetDead: false);
        var areaRes = CustomHotkeyTargetResolver.Resolve(in frame, new("custom.hotkey.1", 3569, "Asylum", CustomHotkeyTargetKind.PartySlot, 2), areaInfo, null, null);
        Assert.True(areaRes.Succeeded);
        Assert.Equal(ResolvedActionTargetKind.Location, areaRes.Target!.Value.Kind);
        Assert.Equal(new Vector3(2, 0, 3), areaRes.Target.Value.Location);

        // 缺失焦点目标时返回 TargetMissing
        var missingRes = CustomHotkeyTargetResolver.Resolve(in frame, new("custom.hotkey.1", 101, "Skill", CustomHotkeyTargetKind.FocusTarget), hostileOnly, null, null);
        Assert.False(missingRes.Succeeded);
        Assert.Equal(ContractErrorCode.TargetMissing, missingRes.ErrorCode);
    }

    [Fact]
    public void CustomHotkeyActionCatalogMergesJobActionsAndFallsBackOffline()
    {
        var data = new StubJobActionData(new()
        {
            [JobId.Bard] =
            [
                new JobActionInfo(101, "Heavy Shot", 101, 1, false, true, false, false, true, false, false, false),
                new JobActionInfo(7557, "Peloton", 104, 20, true, false, false, true, false, false, false, false),
            ],
        });

        var actions = CustomHotkeyActionCatalog.GetActionsForRotation([JobId.Bard], ActionCatalog.Empty, data);
        Assert.Equal(2, actions.Count);
        Assert.Equal((uint)101, actions[0].ActionId);
        Assert.Equal((uint)7557, actions[1].ActionId);

        // 离线无 Lumina 数据时回退内置 JobCatalog + ACR ActionCatalog
        var fallbackCatalog = new ActionCatalog([new(new("custom.extra"), ContractActionKind.Ogcd, 99999, ActionTargetCompatibility.Self, false)]);
        var fallback = CustomHotkeyActionCatalog.GetActionsForRotation([JobId.Bard], fallbackCatalog, data: null);
        Assert.NotEmpty(fallback);
        Assert.Contains(fallback, a => a.ActionId == 99999 && a.Name == "custom.extra");
    }

    [Fact]
    public async Task RotationUiServiceCustomHotkeysPersistSurviveOutOfOrderRecoveryAndDetectConflicts()
    {
        using var dir = new TemporaryDirectory();
        var ui = new RotationUiService();
        var identity = new RotationIdentity(new("demo.pkg"), new("demo.rot"));
        var baseUi = new RotationUi([], [], [new("builtin", "builtin.label", new HotkeyChord(0x41), new Binding(BindingKind.Command, "ping"))]);

        await using (var session = ui.CreateSession(identity, PackageSessionKey.Create("s1"), dir.Path, baseUi, new HashSet<string> { "ping" }))
        {
            var custom = session.AddCustomHotkey(7557, "Peloton", CustomHotkeyTargetKind.PartySlot, partySlot: 4);
            Assert.NotNull(custom);
            Assert.Equal("custom.hotkey.1", custom!.Key);
            Assert.True(session.SetHotkey(custom.Key, enabled: true, new HotkeyChord(0x41))); // 与 builtin 同键位
            Assert.True(session.UpdateCustomHotkey(custom.Key, 7557, "Peloton", CustomHotkeyTargetKind.FocusTarget, partySlot: 1, combatOnly: false));

            // 隐藏该自定义热键以验证 layout 与 hotkeys 乱序恢复时不丢状态
            var hotkeyPane = Assert.Single(session.OverlayLayout.Panes, p => p.PaneKey == RotationUiService.SynthesizedHotkeysPaneKey);
            Assert.Contains(custom.Key, hotkeyPane.Order);
            Assert.True(session.ApplyOverlayLayout(OverlayLayoutEdit.Update(session.OverlayLayout, hotkeyPane.PaneKey, p => p with { Hidden = [custom.Key] })));

            // 跨内置与自定义热键冲突检测
            var peers = HotkeyConflicts.FindPeers(session.AllHotkeys, session);
            Assert.Contains(custom.Key, peers["builtin"]);
            Assert.Contains("builtin", peers[custom.Key]);
            Assert.Equal("Peloton", AcrHubWindow.FormatConflictLabels(session.AllHotkeys, peers["builtin"], k => OverlayItemHelper.OverlayItemLabel(session, k)));

            // 热键触发与点击触发均派发 CustomAction
            HotkeyDispatch? keyboardDispatch = null;
            Assert.True(session.EvaluateHotkeys(new HostInputState(true, false, false, true, new HashSet<int> { 0x41 }, false, false, false, MonotonicMs: 2_000), d =>
            {
                if (d.Kind == HotkeyDispatchKind.CustomAction)
                {
                    keyboardDispatch = d;
                    return true;
                }
                return false;
            }));
            Assert.NotNull(keyboardDispatch);
            Assert.Equal(custom.Key, keyboardDispatch!.Value.HotkeyKey);
            Assert.Equal(CustomHotkeyTargetKind.FocusTarget, keyboardDispatch.Value.CustomHotkey!.TargetKind);

            // 松开按键并推进时间超过 1 秒保底间隔后，点击触发同样派发 CustomAction
            session.EvaluateHotkeys(new HostInputState(true, false, false, true, new HashSet<int>(), false, false, false, MonotonicMs: 3_100), static _ => false);
            HotkeyDispatch? clickDispatch = null;
            Assert.True(session.InvokeHotkey(custom.Key, d => { clickDispatch = d; return true; }));
            Assert.Equal(HotkeyDispatchKind.CustomAction, clickDispatch!.Value.Kind);
        }

        // 重建会话：确认从磁盘恢复后保留自定义热键、释放对象、键位绑定与隐藏状态
        await using (var reloaded = ui.CreateSession(identity, PackageSessionKey.Create("s2"), dir.Path, baseUi, new HashSet<string> { "ping" }))
        {
            await WaitForRecoveryAsync(reloaded, "custom.hotkey.1");
            var restored = Assert.Single(reloaded.CustomHotkeys);
            Assert.Equal("custom.hotkey.1", restored.Key);
            Assert.Equal((uint)7557, restored.ActionId);
            Assert.Equal(CustomHotkeyTargetKind.FocusTarget, restored.TargetKind);

            var (enabled, chord) = reloaded.ReadHotkey(restored.Key);
            Assert.True(enabled);
            Assert.Equal(0x41, chord.KeyCode);

            var hotkeyPane = Assert.Single(reloaded.OverlayLayout.Panes, p => p.PaneKey == RotationUiService.SynthesizedHotkeysPaneKey);
            Assert.Contains(restored.Key, hotkeyPane.Order);
            Assert.Contains(restored.Key, hotkeyPane.Hidden);

            // 删除自定义热键并校验同步从布局与热键列表移除
            Assert.True(reloaded.RemoveCustomHotkey(restored.Key));
            Assert.Empty(reloaded.CustomHotkeys);
            hotkeyPane = Assert.Single(reloaded.OverlayLayout.Panes, p => p.PaneKey == RotationUiService.SynthesizedHotkeysPaneKey);
            Assert.DoesNotContain(restored.Key, hotkeyPane.Order);
            Assert.DoesNotContain(restored.Key, hotkeyPane.Hidden);
        }

        // 模拟 overlay-layout.json 与 rotation-hotkeys.json 落盘读写后的正确性
        var hotkeysJson = await File.ReadAllTextAsync(Path.Combine(dir.Path, RotationUiService.HotkeysFile), TestContext.Current.CancellationToken);
        using var doc = JsonDocument.Parse(hotkeysJson);
        Assert.Equal(JsonValueKind.Array, doc.RootElement.GetProperty("payload").GetProperty("customHotkeys").ValueKind);
        Assert.Equal(0, doc.RootElement.GetProperty("payload").GetProperty("customHotkeys").GetArrayLength());
    }

    [Fact]
    public async Task CombatRoutineServiceExecutesUnlistedCustomHotkeyActionAndWaitsNonBlockingWhileOnCooldown()
    {
        const uint unlistedOgcdId = 3568; // 不在 ACR ActionCatalog 中的技能
        var usedActions = new List<(uint ActionId, ResolvedActionTarget Target)>();
        var actionReady = false;
        var remainingGcdMs = 1_500f;

        var actionApi = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) or nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => (uint)args![0]! != unlistedOgcdId || actionReady,
            nameof(IMemApiAction.IsReadyOnTarget) => (uint)args![0]! != unlistedOgcdId || actionReady,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetRemainingGCDMs) => remainingGcdMs,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            nameof(IMemApiAction.ReadActionSequence) => new ActionSequenceRead(true, false, 1, 0),
            nameof(IMemApiAction.TryUseAction) => RecordUse((uint)args![0]!, (ResolvedActionTarget)args[2]!, usedActions),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        var dataApi = new StubJobActionData(new(), new()
        {
            [unlistedOgcdId] = new ActionTargetInfo(IsGcd: false, TargetArea: false, CanTargetSelf: true, CanTargetHostile: false, CanTargetParty: true, CanTargetAlly: true, CanTargetDead: false),
        });

        var ui = new RotationUiService();
        using var dir = new TemporaryDirectory();
        var identity = new RotationIdentity(new("custom.pkg"), new("custom.rot"));
        var sessionKey = PackageSessionKey.Create("custom-hk-test");
        await using var uiSession = ui.CreateSession(
            identity,
            sessionKey,
            dir.Path,
            new([], [], []),
            new HashSet<string>());
        ui.SetCurrent(uiSession);

        using var fixture = new CustomHotkeyServiceFixture(actionApi, dataApi, FocusId, identity, sessionKey, uiSession);

        var custom = uiSession.AddCustomHotkey(unlistedOgcdId, "CustomHeal", CustomHotkeyTargetKind.FocusTarget);
        Assert.NotNull(custom);
        Assert.True(uiSession.SetHotkey(custom!.Key, enabled: true, new HotkeyChord(0x42)));

        var dispatcher = new BindingDispatcher(fixture.Service, ui);
        var timeline = new TimelineInterpreter();

        // 1) 首帧先让服务采一帧，建立 LastFrame 与 LastHostState（此时处于 GCD 冷却中，常规 GCD 暂不出手）
        fixture.Step(nowMs: 1_000, ui, dispatcher, timeline, pressedKey: null);

        // 2) GCD 就绪且自定义能力技冷却未好时按自定义热键：请求入队等待，不阻塞常规循环（常规 GCD 正常出手）
        usedActions.Clear();
        remainingGcdMs = 0f;
        fixture.Step(nowMs: 1_100, ui, dispatcher, timeline, pressedKey: 0x42);
        Assert.DoesNotContain(usedActions, x => x.ActionId == unlistedOgcdId);
        Assert.Contains(usedActions, x => x.ActionId == CustomHotkeyServiceFixture.RegularGcdId);

        // 3) 下一轮 GCD 转起、进入能力技插槽窗口且冷却在 TTL 内转好：无需再按键，自定义热键自动插槽释放到焦点目标
        usedActions.Clear();
        remainingGcdMs = 2_400f;
        actionReady = true;
        fixture.Step(nowMs: 1_300, ui, dispatcher, timeline, pressedKey: null);
        var executed = Assert.Single(usedActions, x => x.ActionId == unlistedOgcdId);
        Assert.Equal(ResolvedActionTargetKind.ObjectId, executed.Target.Kind);
        Assert.Equal(FocusId, executed.Target.ObjectId);

        // 4) 脱战状态（CombatOnly = false）下仍可通过自定义热键释放技能
        usedActions.Clear();
        fixture.InCombat = false;
        fixture.Step(nowMs: 2_500, ui, dispatcher, timeline, pressedKey: null); // 松开按键避免被前一次按下抑制
        fixture.Step(nowMs: 2_600, ui, dispatcher, timeline, pressedKey: 0x42);
        var outOfCombatExecuted = Assert.Single(usedActions, x => x.ActionId == unlistedOgcdId);
        Assert.Equal(FocusId, outOfCombatExecuted.Target.ObjectId);
    }

    [Theory]
    [InlineData("HoldCasts")]
    [InlineData("ForceCancelCast")]
    [InlineData("MaxCastTimeMs")]
    public async Task CastingCustomHotkeyIsDeferredByCastGatesAndExecutesOnceCleared(string restrictionKind)
    {
        const uint castGcdId = 35680;
        var usedActions = new List<(uint ActionId, ResolvedActionTarget Target)>();
        var remainingGcdMs = 1_500f;
        var isMoving = false;
        var forceCancel = false;
        var maxCastSeconds = float.MaxValue;

        var actionApi = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) or nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) or nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetCastTimeMs) => (uint)args![0]! == castGcdId ? 2_500L : 0L,
            nameof(IMemApiAction.GetRemainingGCDMs) => remainingGcdMs,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            nameof(IMemApiAction.ReadActionSequence) => new ActionSequenceRead(true, false, 1, 0),
            nameof(IMemApiAction.TryUseAction) => RecordUse((uint)args![0]!, (ResolvedActionTarget)args[2]!, usedActions),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        var dataApi = new StubJobActionData(new(), new()
        {
            [castGcdId] = new ActionTargetInfo(IsGcd: true, TargetArea: false, CanTargetSelf: false, CanTargetHostile: true, CanTargetParty: false, CanTargetAlly: false, CanTargetDead: false),
        });

        var ui = new RotationUiService();
        using var dir = new TemporaryDirectory();
        var identity = new RotationIdentity(new("custom.cast.pkg"), new("custom.cast.rot"));
        var sessionKey = PackageSessionKey.Create($"custom-cast-{restrictionKind}");
        await using var uiSession = ui.CreateSession(identity, sessionKey, dir.Path, new([], [], []), new HashSet<string>());
        ui.SetCurrent(uiSession);

        var pluginInterface = CreateBossModPluginInterface(
            () => isMoving,
            () => forceCancel,
            () => maxCastSeconds);
        using var fixture = new CustomHotkeyServiceFixture(actionApi, dataApi, FocusId, identity, sessionKey, uiSession, pluginInterface: pluginInterface);

        var custom = uiSession.AddCustomHotkey(castGcdId, "CustomCastGcd", CustomHotkeyTargetKind.CurrentTarget);
        Assert.NotNull(custom);
        Assert.True(uiSession.SetHotkey(custom!.Key, enabled: true, new HotkeyChord(0x43)));

        var dispatcher = new BindingDispatcher(fixture.Service, ui);
        var timeline = new TimelineInterpreter();

        // 首帧建立基准快照
        fixture.Step(nowMs: 1_000, ui, dispatcher, timeline, pressedKey: null);

        // 激活对应禁读条/限时门控后按自定义读条技能：自定义技能排队拦截，常规瞬发 GCD 正常出手
        switch (restrictionKind)
        {
            case "HoldCasts":
                isMoving = true;
                break;
            case "ForceCancelCast":
                forceCancel = true;
                break;
            case "MaxCastTimeMs":
                maxCastSeconds = 1.0f;
                break;
        }

        usedActions.Clear();
        remainingGcdMs = 0f;
        fixture.Step(nowMs: 1_100, ui, dispatcher, timeline, pressedKey: 0x43);
        Assert.DoesNotContain(usedActions, x => x.ActionId == castGcdId);
        Assert.Contains(usedActions, x => x.ActionId == CustomHotkeyServiceFixture.RegularGcdId);

        // 限制仍在时多推进一帧：候选仍保留在队列等待，不放行
        usedActions.Clear();
        remainingGcdMs = 2_400f;
        fixture.Step(nowMs: 1_200, ui, dispatcher, timeline, pressedKey: null);
        Assert.DoesNotContain(usedActions, x => x.ActionId == castGcdId);

        // 解除禁读条限制且 GCD 就绪：无需再次按键，原排队的自定义读条技能立即释放
        isMoving = false;
        forceCancel = false;
        maxCastSeconds = float.MaxValue;
        usedActions.Clear();
        remainingGcdMs = 0f;
        fixture.Step(nowMs: 3_500, ui, dispatcher, timeline, pressedKey: null);
        var executed = Assert.Single(usedActions, x => x.ActionId == castGcdId);
        Assert.Equal(CurrentEnemyId, executed.Target.ObjectId);
    }

    [Fact]
    public async Task CustomHotkeyWaitingOnCooldownDoesNotEmitProbeOrNotUsableDiagnostics()
    {
        const uint unlistedOgcdId = 3568;
        var usedActions = new List<(uint ActionId, ResolvedActionTarget Target)>();
        var actionReady = false;
        var remainingGcdMs = 1_500f;

        var actionApi = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) or nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => (uint)args![0]! != unlistedOgcdId || actionReady,
            nameof(IMemApiAction.IsReadyOnTarget) => (uint)args![0]! != unlistedOgcdId || actionReady,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetRemainingGCDMs) => remainingGcdMs,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            nameof(IMemApiAction.ReadActionSequence) => new ActionSequenceRead(true, false, 1, 0),
            nameof(IMemApiAction.TryUseAction) => RecordUse((uint)args![0]!, (ResolvedActionTarget)args[2]!, usedActions),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        var dataApi = new StubJobActionData(new(), new()
        {
            [unlistedOgcdId] = new ActionTargetInfo(IsGcd: false, TargetArea: false, CanTargetSelf: true, CanTargetHostile: false, CanTargetParty: true, CanTargetAlly: true, CanTargetDead: false),
        });

        using var logDir = new TemporaryDirectory();
        var clock = new FakeClock(1_000);
        CombatLog.ClearCurrent();
        using var logSession = new CombatLogSession(logDir.Path, "1.0.0-test", clock);
        CombatLog.SetCurrent(logSession);
        try
        {
            var ui = new RotationUiService();
            using var dir = new TemporaryDirectory();
            var identity = new RotationIdentity(new("custom.diag.pkg"), new("custom.diag.rot"));
            var sessionKey = PackageSessionKey.Create("custom-diag-test");
            await using var uiSession = ui.CreateSession(identity, sessionKey, dir.Path, new([], [], []), new HashSet<string>());
            ui.SetCurrent(uiSession);

            var spyProbe = new SpyWorldProbe();
            using var fixture = new CustomHotkeyServiceFixture(actionApi, dataApi, FocusId, identity, sessionKey, uiSession, probe: spyProbe);

            var custom = uiSession.AddCustomHotkey(unlistedOgcdId, "CustomHeal", CustomHotkeyTargetKind.FocusTarget);
            Assert.NotNull(custom);
            Assert.True(uiSession.SetHotkey(custom!.Key, enabled: true, new HotkeyChord(0x44)));

            var dispatcher = new BindingDispatcher(fixture.Service, ui);
            var timeline = new TimelineInterpreter();

            clock.NowMs = 1_000;
            fixture.Step(nowMs: 1_000, ui, dispatcher, timeline, pressedKey: null);

            // 按下热键时处于冷却，随后连续推进 4 帧等待期：不应触发 Probe 阻塞记录或 sched.exec.not_usable 日志
            remainingGcdMs = 2_400f;
            clock.NowMs = 1_100;
            fixture.Step(nowMs: 1_100, ui, dispatcher, timeline, pressedKey: 0x44);
            for (var step = 1; step <= 4; step++)
            {
                var now = 1_100 + step * 100;
                clock.NowMs = now;
                fixture.Step(nowMs: now, ui, dispatcher, timeline, pressedKey: null);
            }

            Assert.DoesNotContain(usedActions, x => x.ActionId == unlistedOgcdId);
            Assert.Equal(0, spyProbe.BlockedCount);

            // 冷却转好后正常释放
            actionReady = true;
            clock.NowMs = 1_600;
            fixture.Step(nowMs: 1_600, ui, dispatcher, timeline, pressedKey: null);
            Assert.Contains(usedActions, x => x.ActionId == unlistedOgcdId);
            Assert.Equal(0, spyProbe.BlockedCount);

            // 结束战斗刷盘后核对 CombatLog：全过程零 sched.exec.not_usable
            var activePath = logSession.ActiveFilePath!;
            fixture.InCombat = false;
            clock.NowMs = 1_700;
            fixture.Step(nowMs: 1_700, ui, dispatcher, timeline, pressedKey: null);

            var lines = File.ReadAllLines(activePath);
            var notUsableCount = lines.Count(line => line.Contains("\"sched.exec.not_usable\"", StringComparison.Ordinal));
            Assert.Equal(0, notUsableCount);
        }
        finally
        {
            CombatLog.ClearCurrent();
        }
    }

    [Fact]
    public async Task FallbackActionTargetInfoSupportsFriendlyAndRaiseCustomHotkeysWhenDataReturnsNull()
    {
        const uint esunaId = 7568; // WhiteMage 友方驱散（DispelsTargetStatus = true）
        const uint raiseId = 125;  // WhiteMage 复活（RequiresDeadPlayer = true）
        const ulong deadAllyId = 30;
        var usedActions = new List<(uint ActionId, ResolvedActionTarget Target)>();
        var remainingGcdMs = 0f;
        var esunaInRange = false;

        var actionApi = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) or nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => (uint)args![0]! != esunaId || esunaInRange,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => (uint)args![0]! == esunaId && !esunaInRange
                ? ActionRangeCheck.OutOfRange
                : ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetCastTimeMs) => (uint)args![0]! == raiseId ? 8_000L : 0L,
            nameof(IMemApiAction.GetRemainingGCDMs) => remainingGcdMs,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            nameof(IMemApiAction.ReadActionSequence) => new ActionSequenceRead(true, false, 1, 0),
            nameof(IMemApiAction.TryUseAction) => RecordUse((uint)args![0]!, (ResolvedActionTarget)args[2]!, usedActions),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        // 模拟离线/模拟器口径：_data.GetActionTargetInfo 始终返回 null
        var dataApi = new StubJobActionData(new(), actionInfos: null);

        var ui = new RotationUiService();
        using var dir = new TemporaryDirectory();
        var identity = new RotationIdentity(new("custom.fb.pkg"), new("custom.fb.rot"));
        var sessionKey = PackageSessionKey.Create("custom-fallback-test");
        await using var uiSession = ui.CreateSession(identity, sessionKey, dir.Path, new([], [], []), new HashSet<string>());
        ui.SetCurrent(uiSession);

        var spyProbe = new SpyWorldProbe();
        var extraEntities = new[]
        {
            Entity(deadAllyId, 300, CombatEntityCategory.PartyMember, isHostile: false, isDead: true, hp: 0, maxHp: 100_000, new Vector3(4, 0, 5)),
        };
        var extraParty = new[]
        {
            new PartyMemberSnapshot(3, deadAllyId, JobId.Bard, 100, 0, 100_000, 10_000, 10_000, true),
        };
        using var fixture = new CustomHotkeyServiceFixture(
            actionApi,
            dataApi,
            FocusId,
            identity,
            sessionKey,
            uiSession,
            jobId: JobId.WhiteMage,
            probe: spyProbe,
            extraEntities: extraEntities,
            extraParty: extraParty);

        var esunaHotkey = uiSession.AddCustomHotkey(esunaId, "CustomEsuna", CustomHotkeyTargetKind.FocusTarget);
        var raiseHotkey = uiSession.AddCustomHotkey(raiseId, "CustomRaise", CustomHotkeyTargetKind.Default);
        Assert.NotNull(esunaHotkey);
        Assert.NotNull(raiseHotkey);
        Assert.True(uiSession.SetHotkey(esunaHotkey!.Key, enabled: true, new HotkeyChord(0x45)));
        Assert.True(uiSession.SetHotkey(raiseHotkey!.Key, enabled: true, new HotkeyChord(0x46)));

        var dispatcher = new BindingDispatcher(fixture.Service, ui);
        var timeline = new TimelineInterpreter();

        fixture.Step(nowMs: 1_000, ui, dispatcher, timeline, pressedKey: null);

        // 1) 友方技能 Esuna：队友超距时在队列等待而不因预检缺失回退而误报错或写阻塞探针，进入射程后成功释放给焦点队友
        usedActions.Clear();
        fixture.Step(nowMs: 1_100, ui, dispatcher, timeline, pressedKey: 0x45);
        Assert.DoesNotContain(usedActions, x => x.ActionId == esunaId);
        Assert.Equal(0, spyProbe.BlockedCount);

        remainingGcdMs = 2_400f;
        fixture.Step(nowMs: 1_200, ui, dispatcher, timeline, pressedKey: null);
        Assert.Equal(0, spyProbe.BlockedCount);

        esunaInRange = true;
        remainingGcdMs = 0f;
        usedActions.Clear();
        fixture.Step(nowMs: 3_500, ui, dispatcher, timeline, pressedKey: null);
        var esunaExec = Assert.Single(usedActions, x => x.ActionId == esunaId);
        Assert.Equal(FocusId, esunaExec.Target.ObjectId);

        // 2) 复活技能 Raise（WhiteMage 125，RequiresDeadPlayer=true）：FallbackActionTargetInfo 识别为友方/死目标，选中倒地队友并成功释放
        remainingGcdMs = 2_400f;
        fixture.Step(nowMs: 3_600, ui, dispatcher, timeline, pressedKey: null);

        remainingGcdMs = 0f;
        usedActions.Clear();
        fixture.Step(nowMs: 6_000, ui, dispatcher, timeline, pressedKey: 0x46);
        var raiseExec = Assert.Single(usedActions, x => x.ActionId == raiseId);
        Assert.Equal(deadAllyId, raiseExec.Target.ObjectId);
    }

    private static ActionUseResult RecordUse(uint actionId, ResolvedActionTarget target, List<(uint ActionId, ResolvedActionTarget Target)> list)
    {
        list.Add((actionId, target));
        return ActionUseResult.Success;
    }

    private static async Task WaitForRecoveryAsync(IRotationUiSession session, string expectedKey)
    {
        for (var i = 0; i < 60; i++)
        {
            session.PublishFrame();
            if (session.CustomHotkeys.Count > 0
                && session.OverlayLayout.Panes.Any(p => p.Order.Contains(expectedKey) && p.Hidden.Contains(expectedKey)))
                return;
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Fail($"Timed out waiting for recovered custom hotkey '{expectedKey}'.");
    }

    private static void AssertTargetObject(
        CombatFrame frame,
        CustomHotkeyTargetKind kind,
        byte slot,
        ActionTargetInfo? info,
        ulong? focusId,
        ulong? mouseOverId,
        ulong expectedObjectId)
    {
        var result = CustomHotkeyTargetResolver.Resolve(
            in frame,
            new("custom.hotkey.test", 101, "Test", kind, slot),
            info,
            focusId,
            mouseOverId);
        Assert.True(result.Succeeded, $"Expected target kind {kind} (slot {slot}) to succeed, got {result.ErrorCode}");
        Assert.Equal(ResolvedActionTargetKind.ObjectId, result.Target!.Value.Kind);
        Assert.Equal(expectedObjectId, result.Target.Value.ObjectId);
    }

    private static CombatFrame BuildSampleFrame()
    {
        var entities = new[]
        {
            Entity(PlayerId, 100, CombatEntityCategory.Friendly, false, false, 90_000, 100_000, new Vector3(1, 0, 1)),
            Entity(CurrentEnemyId, 900, CombatEntityCategory.Hostile, true, false, 500_000, 500_000, new Vector3(10, 0, 0), currentTargetId: AllyThreeId),
            Entity(AllyTwoId, 200, CombatEntityCategory.PartyMember, false, false, 20_000, 100_000, new Vector3(2, 0, 3)),
            Entity(AllyThreeId, 300, CombatEntityCategory.PartyMember, false, false, 80_000, 100_000, new Vector3(4, 0, 5)),
            Entity(FocusId, 400, CombatEntityCategory.PartyMember, false, false, 95_000, 100_000, new Vector3(6, 0, 7)),
            Entity(MouseOverId, 500, CombatEntityCategory.PartyMember, false, false, 98_000, 100_000, new Vector3(8, 0, 9)),
            Entity(LastHostileId, 600, CombatEntityCategory.Hostile, true, false, 300_000, 500_000, new Vector3(12, 0, 0)),
            Entity(LastPartyId, 700, CombatEntityCategory.PartyMember, false, false, 85_000, 100_000, new Vector3(14, 0, 0)),
        };

        var party = new PartyMemberSnapshot[]
        {
            new(1, PlayerId, JobId.WhiteMage, 100, 90_000, 100_000, 10_000, 10_000, false),
            new(2, AllyTwoId, JobId.Paladin, 100, 20_000, 100_000, 10_000, 10_000, false),
            new(3, AllyThreeId, JobId.Bard, 100, 80_000, 100_000, 10_000, 10_000, false),
            new(4, LastPartyId, JobId.Sage, 100, 85_000, 100_000, 10_000, 10_000, false),
        };

        var player = new PlayerSnapshot(PlayerId, JobId.WhiteMage, 100, new Vector3(1, 0, 1), 0f, 90_000, 100_000, 10_000, 10_000,
            false, false, null, null, false, true, CurrentEnemyId);
        var memory = new TargetMemorySnapshot(
            Hostile: new(LastHostileId, CombatEntityCategory.Hostile, 1_000, 1, 1) { DataId = 600 },
            PartyMember: new(LastPartyId, CombatEntityCategory.PartyMember, 1_000, 1, 1) { DataId = 700 },
            Friendly: null);

        return new CombatFrame(
            new CombatFrameHeader(1_000, 1, 1),
            player,
            new CurrentTargetSnapshot(CurrentEnemyId),
            party,
            entities,
            Array.Empty<StatusSnapshot>(),
            null,
            Array.Empty<ActionStateSnapshot>(),
            new EncounterSnapshot(true, 1, null, 1, null, DutyState.InProgress, 1, false, false, false, null),
            default,
            default,
            default,
            default,
            memory);
    }

    private static EntitySnapshot Entity(
        ulong objectId,
        uint dataId,
        CombatEntityCategory category,
        bool isHostile,
        bool isDead,
        uint hp,
        uint maxHp,
        Vector3 position,
        ulong? currentTargetId = null) =>
        new(objectId, dataId, category, position, 0.5f, 0f, null, false, null, null, true, isHostile, isDead, true, hp, maxHp, 10_000, 10_000, currentTargetId);

    private sealed class StubJobActionData(
        Dictionary<JobId, IReadOnlyList<JobActionInfo>> jobActions,
        Dictionary<uint, ActionTargetInfo>? actionInfos = null) : IMemApiData
    {
        public string? GetActionName(uint actionId) => null;
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = description = macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public IReadOnlyList<JobActionInfo> GetJobActions(JobId job) =>
            jobActions.TryGetValue(job, out var list) ? list : [];
        public ActionTargetInfo? GetActionTargetInfo(uint actionId) =>
            actionInfos is not null && actionInfos.TryGetValue(actionId, out var info) ? info : null;
    }

    private static IDalamudPluginInterface CreateBossModPluginInterface(
        Func<bool> isMoving,
        Func<bool> forceCancel,
        Func<float> maxCastTimeSeconds)
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var movementGate = CreateGate(isMoving);
        var forceCancelGate = CreateGate(forceCancel);
        var forceCancelAiGate = CreateGate(static () => false);
        var maxCastGate = CreateGate(maxCastTimeSeconds);
        var noDamageGate = CreateGate(static () => float.MaxValue);
        var specialTypeGate = CreateGate(static () => 0);
        return DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
        {
            "GetPluginConfigDirectory" => Path.GetTempPath(),
            "get_InstalledPlugins" => new[] { plugin },
            "GetIpcSubscriber" => args?[0] switch
            {
                "BossMod.Movement.IsMoving" => movementGate,
                "BossMod.Hints.MaxCastTime" => maxCastGate,
                "BossMod.Timeline.NextRaidwideIn" => noDamageGate,
                "BossMod.Hints.NextRaidwideDamageIn" => noDamageGate,
                "BossMod.Timeline.NextTankbusterIn" => noDamageGate,
                "BossMod.Hints.NextTankbusterDamageIn" => noDamageGate,
                "BossMod.Hints.ForceCancelCastMechanic" => forceCancelGate,
                "BossMod.Hints.ForceCancelCastMechanicAI" => forceCancelAiGate,
                "BossMod.Hints.SpecialModeType" => specialTypeGate,
                "BossMod.Hints.SpecialModeIn" => noDamageGate,
                "BossMod.Timeline.NextKnockbackIn" => noDamageGate,
                "BossMod.Hints.NextKnockbackIn" => noDamageGate,
                _ => throw new InvalidOperationException($"Unexpected IPC: {args?[0]}"),
            },
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        static ICallGateSubscriber<T> CreateGate<T>(Func<T> read) =>
            DispatchProxyStub.Create<ICallGateSubscriber<T>>((method, _) => method.Name switch
            {
                "get_HasFunction" => true,
                "InvokeFunc" => read(),
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
    }

    private sealed class FakeClock(long initialMs) : IClock
    {
        public long NowMs { get; set; } = initialMs;
        public long ElapsedMs => NowMs;
        public long ElapsedMicroseconds => NowMs * 1_000L;
    }

    private sealed class SpyWorldProbe : IWorldProbe
    {
        public int BlockedCount { get; private set; }
        public void ObserveFrame(in CombatFrame frame, IReadOnlyDictionary<string, SettingValue>? settings = null) { }
        public void ObserveUse(in ActionIntent intent, uint actualId, in ResolvedActionTarget target, ActionUseResult result, in CombatFrame frame, IReadOnlyDictionary<string, SettingValue>? settings = null) { }
        public void ObserveBlocked(ContractErrorCode code, in ActionIntent intent, uint actualId, in ResolvedActionTarget target, in CombatFrame frame, ActionRangeCheck rangeCheck, IReadOnlyDictionary<string, SettingValue>? settings = null)
            => BlockedCount++;
        public void FlushSummary() { }
    }

    private sealed class CustomHotkeyServiceFixture : ICombatFrameSnapshotSource, IDisposable
    {
        public const uint RegularGcdId = 98;
        private readonly List<EntitySnapshot> _entities;
        private readonly PartyMemberSnapshot[] _party;
        private readonly ulong? _focusId;
        private readonly JobId _jobId;
        private readonly HotkeyCapture _capture = new();
        private readonly PackageInvocationRegistry _registry;
        private readonly PackageSessionKey _sessionKey;
        private long _nowMs = 1_000;

        public bool InCombat { get; set; } = true;
        public CombatRoutineService Service { get; }
        public PackageRotationProxy Rotation { get; }

        public CustomHotkeyServiceFixture(
            IMemApiAction actionApi,
            IMemApiData dataApi,
            ulong? focusId,
            RotationIdentity identity,
            PackageSessionKey sessionKey,
            IRotationUiSession uiSession,
            JobId jobId = JobId.Bard,
            IWorldProbe? probe = null,
            IDalamudPluginInterface? pluginInterface = null,
            IEnumerable<EntitySnapshot>? extraEntities = null,
            IEnumerable<PartyMemberSnapshot>? extraParty = null)
        {
            _focusId = focusId;
            _jobId = jobId;
            _sessionKey = sessionKey;
            _entities =
            [
                Entity(PlayerId, 100, CombatEntityCategory.Friendly, false, false, 90_000, 100_000, new Vector3(1, 0, 1)),
                Entity(CurrentEnemyId, 900, CombatEntityCategory.Hostile, true, false, 500_000, 500_000, new Vector3(10, 0, 0)),
                Entity(FocusId, 400, CombatEntityCategory.PartyMember, false, false, 50_000, 100_000, new Vector3(5, 0, 0)),
            ];
            if (extraEntities is not null)
                _entities.AddRange(extraEntities);
            var partyList = new List<PartyMemberSnapshot>
            {
                new(1, PlayerId, jobId, 100, 90_000, 100_000, 10_000, 10_000, false),
                new(2, FocusId, JobId.Paladin, 100, 50_000, 100_000, 10_000, 10_000, false),
            };
            if (extraParty is not null)
                partyList.AddRange(extraParty);
            _party = [.. partyList];

            var targetApi = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name switch
            {
                $"get_{nameof(IMemApiTarget.FocusTargetObjectId)}" => _focusId,
                _ => DispatchProxyStub.Default(method.ReturnType),
            });

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            var auras = DispatchProxyStub.Create<IMemApiAura>((method, _) => method.Name == nameof(IMemApiAura.IsInCombat)
                ? InCombat
                : DispatchProxyStub.Default(method.ReturnType));
            Service = new CombatRoutineService(
                actionApi,
                auras,
                CombatRoutineServiceStubs.Client(),
                this,
                config,
                pluginInterface ?? CombatRoutineServiceStubs.PluginInterface(),
                new EncounterTimelineLoader(),
                null,
                probe ?? new WorldProbe(config, actionApi, auras),
                data: dataApi,
                targets: targetApi);

            var catalog = new ActionCatalog([
                new(new("regular.gcd"), ContractActionKind.Gcd, RegularGcdId, ActionTargetCompatibility.Hostile, false),
            ]);
            _registry = new PackageInvocationRegistry();
            _registry.RegisterSession(sessionKey, () => { });
            ResolverCallback resolve = (_, _) => ResolverResult.Execute(new ActionIntent(new("regular.gcd"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget));
            var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
                .ActionCatalog(catalog)
                .Resolver(ResolverLane.Gcd, "gcd", resolve)
                .Freeze();
            var metadata = new RotationMetadata(
                identity,
                "custom-test",
                "test",
                [jobId],
                1,
                100,
                "Combat",
                ResolverRegistrations: frozen.Resolvers,
                ActionCatalog: catalog);
            var callbacks = new PackageCallbackMap
            {
                Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { ["Gcd:gcd"] = _registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve) },
                Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
                Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            };
            Rotation = new PackageRotationProxy(_registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
            ((ICombatRoutineHost)Service).SetCurrentRotation(new LoadedRotation("custom", "custom.dll", Rotation, uiSession, metadata.Identity, sessionKey));
            Service.IsStopped = false;
            Service.IsPaused = false;
            Service.IsEnabled = true;
        }

        public void Dispose()
        {
            Service.Dispose();
            _registry.Close(_sessionKey);
        }

        public void Step(long nowMs, RotationUiService ui, BindingDispatcher dispatcher, TimelineInterpreter timeline, int? pressedKey)
        {
            _nowMs = nowMs;
            var input = new StubHotkeyInput(pressedKey is { } key ? new HashSet<int> { key } : new HashSet<int>());
            var hotkeys = new CombatRoutineHotkeys(ui, dispatcher, input, _capture);
            Service.ProcessFrame(hotkeys, timeline, dispatcher);
        }

        public long MonotonicTimeMs => _nowMs;
        public bool SupportsEnemyList => false;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) { target = new(CurrentEnemyId); return true; }
        public bool TryReadEncounter(out EncounterSnapshot encounter)
        {
            encounter = new(InCombat, 1, null, 1, null, DutyState.InProgress, 1, false, false, false, null);
            return true;
        }
        public PlayerSnapshot? ReadPlayer() => new(PlayerId, _jobId, 100, new Vector3(1, 0, 1), 0f, 90_000, 100_000, 10_000, 10_000,
            false, false, null, null, false, true, CurrentEnemyId);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            count = _entities.Count;
            for (var i = 0; i < count; i++)
                destination[i] = _entities[i];
            return true;
        }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count)
        {
            count = _party.Length;
            _party.CopyTo(destination);
            return true;
        }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count) { count = 0; return true; }
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
        {
            count = entries.Length;
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                destination[i] = new(entry.Key, Availability.Available, entry.CanonicalId, entry.CanonicalId, true, true, 0, 0, 1, 1, 0, 0, 0, 0, 25, (ActionTargetCompatibility)entry.TargetCompatibility);
            }
            return true;
        }
        public int CopyEvents(long startExclusiveMs, long endInclusiveMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = new(EventLossKind.Complete, null);
            return 0;
        }

        private sealed class StubHotkeyInput(IReadOnlySet<int> pressed) : ICombatHotkeyInput
        {
            public HostInputState Capture(bool isPaused, bool inCombat) =>
                new(true, false, isPaused, inCombat, pressed, false, false, false);
        }
    }
}
