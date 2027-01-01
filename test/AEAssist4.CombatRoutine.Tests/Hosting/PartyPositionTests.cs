using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Scripting;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using Lumina.Text.ReadOnly;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>队内站位标记（MT..D4）契约、职业偏好、临时覆盖与时间轴过滤/访问行为测试。</summary>
public sealed class PartyPositionTests
{
    [Fact]
    public void PartyPositionExtensionsCoverMaskMatchesCombineParseAndShortCodes()
    {
        PartyPosition[] all =
        [
            PartyPosition.MT, PartyPosition.ST,
            PartyPosition.H1, PartyPosition.H2,
            PartyPosition.D1, PartyPosition.D2, PartyPosition.D3, PartyPosition.D4,
        ];

        var combined = PartyPositionMask.None;
        foreach (var pos in all)
        {
            var code = pos.ToShortCode();
            Assert.True(PartyPositionExtensions.TryParse($"  {code.ToLowerInvariant()} ", out var parsed));
            Assert.Equal(pos, parsed);
            var mask = pos.ToMask();
            Assert.NotEqual(PartyPositionMask.None, mask);
            Assert.True(mask.Matches(pos));
            Assert.True(PartyPositionMask.All.Matches(pos));
            combined |= mask;
        }

        Assert.Equal(PartyPositionMask.All, combined);
        Assert.True(PartyPositionMask.All.Matches(PartyPosition.None));
        Assert.False(PartyPositionMask.Tanks.Matches(PartyPosition.None));
        Assert.False(PartyPositionMask.Tanks.Matches(PartyPosition.H1));
        Assert.True(PartyPositionMask.Tanks.Matches(PartyPosition.MT));
        Assert.True(PartyPositionMask.Tanks.Matches(PartyPosition.ST));
        Assert.Equal(PartyPositionMask.Ranged, PartyPositionExtensions.Combine([PartyPosition.D3, PartyPosition.None, PartyPosition.D4]));
        Assert.Equal(["MT", "ST"], PartyPositionMask.Tanks.ToShortCodes());
        Assert.Equal(string.Empty, PartyPosition.None.ToShortCode());
        Assert.False(PartyPositionExtensions.TryParse("D5", out _));
        Assert.False(PartyPositionExtensions.TryParse("", out _));
    }

    [Fact]
    public void PartyPositionDefaultsCoverAllCombatJobsWithRoleFallbackAndNonCombatNone()
    {
        Assert.Equal(23, PartyPositionDefaults.AllCombatJobs.Count);
        foreach (var job in PartyPositionDefaults.AllCombatJobs)
        {
            var pos = PartyPositionDefaults.For(job);
            Assert.NotEqual(PartyPosition.None, pos);
        }

        Assert.Equal(PartyPosition.MT, PartyPositionDefaults.For(JobId.Warrior));
        Assert.Equal(PartyPosition.ST, PartyPositionDefaults.For(JobId.Paladin));
        Assert.Equal(PartyPosition.H1, PartyPositionDefaults.For(JobId.WhiteMage));
        Assert.Equal(PartyPosition.H2, PartyPositionDefaults.For(JobId.Scholar));
        Assert.Equal(PartyPosition.D1, PartyPositionDefaults.For(JobId.Monk));
        Assert.Equal(PartyPosition.D2, PartyPositionDefaults.For(JobId.Dragoon));
        Assert.Equal(PartyPosition.D3, PartyPositionDefaults.For(JobId.Bard));
        Assert.Equal(PartyPosition.D4, PartyPositionDefaults.For(JobId.BlackMage));

        Assert.Equal(PartyPosition.MT, PartyPositionDefaults.For(null, JobRole.Tank));
        Assert.Equal(PartyPosition.H1, PartyPositionDefaults.For(null, JobRole.Healer));
        Assert.Equal(PartyPosition.D1, PartyPositionDefaults.For(null, JobRole.MeleeDps));
        Assert.Equal(PartyPosition.D3, PartyPositionDefaults.For(null, JobRole.RangedDps));
        Assert.Equal(PartyPosition.D4, PartyPositionDefaults.For(null, JobRole.MagicDps));
        Assert.Equal(PartyPosition.None, PartyPositionDefaults.For(JobId.Carpenter));
        Assert.Equal(PartyPosition.None, PartyPositionDefaults.For(null, JobRole.None));
    }

    [Fact]
    public void ConfigurationNormalizeInitializesNullJobPartyPositions()
    {
        var config = new Configuration
        {
            CombatRoutine = new CombatRoutineSettings { JobPartyPositions = null! },
        };

        config.Normalize();

        Assert.NotNull(config.CombatRoutine.JobPartyPositions);
    }

    [Fact]
    public void CombatRoutineServiceResolvesPrecedencePreservesOverrideAcrossWipeAndClearsOnJobOrTerritoryChange()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(1234, 1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Paladin, Role = JobRole.Tank });
        world.SetEncounter(world.Encounter with { InCombat = true, TerritoryId = 1234 });

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        var plugins = CombatRoutineServiceStubs.PluginInterface();
        using var service = CombatRoutineTestHost.Create(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            plugins,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras));

        var dispatcher = new NoOpDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new NoOpHotkeyInput(), new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        void Tick()
        {
            world.Advance(100);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
        }

        // 默认回退到内置职业偏好：骑士 = ST。
        Tick();
        Assert.Equal(PartyPosition.ST, service.PartyPosition);
        Assert.Equal(PartyPosition.ST, service.Snapshot.LastFrame.Player.PartyPosition);
        Assert.False(service.HasCustomPreferredPartyPosition(JobId.Paladin));

        // 持久化职业偏好覆盖内置默认（无临时覆盖时下一帧立即生效）。
        service.SetPreferredPartyPosition(JobId.Paladin, PartyPosition.MT);
        Assert.True(service.HasCustomPreferredPartyPosition(JobId.Paladin));
        Tick();
        Assert.Equal(PartyPosition.MT, service.PartyPosition);
        Assert.Equal(PartyPosition.MT, service.Snapshot.LastFrame.Player.PartyPosition);

        // 战斗中临时覆盖优先于持久化职业偏好，下一帧生效且不修改偏好。
        service.PartyPositionOverride = PartyPosition.H2;
        Tick();
        Assert.Equal(PartyPosition.H2, service.PartyPosition);
        Assert.Equal(PartyPosition.H2, service.Snapshot.LastFrame.Player.PartyPosition);
        Assert.Equal(PartyPosition.MT, service.GetPreferredPartyPosition(JobId.Paladin));

        // 同副本团灭（脱战 -> 再进战）不清除临时覆盖。
        world.SetEncounter(world.Encounter with { InCombat = false, TerritoryId = 1234 });
        Tick();
        world.SetEncounter(world.Encounter with { InCombat = true, TerritoryId = 1234 });
        Tick();
        Assert.Equal(PartyPosition.H2, service.PartyPositionOverride);
        Assert.Equal(PartyPosition.H2, service.Snapshot.LastFrame.Player.PartyPosition);

        // 切职业自动清除临时覆盖并切换至新职业偏好（黑魔默认 D4）。
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Role = JobRole.MagicDps });
        Tick();
        Assert.Null(service.PartyPositionOverride);
        Assert.Equal(PartyPosition.D4, service.PartyPosition);
        Assert.Equal(PartyPosition.D4, service.Snapshot.LastFrame.Player.PartyPosition);

        // 切图自动清除临时覆盖。
        service.PartyPositionOverride = PartyPosition.D3;
        Tick();
        Assert.Equal(PartyPosition.D3, service.Snapshot.LastFrame.Player.PartyPosition);

        world.SetHeader(5678, 1);
        world.SetEncounter(world.Encounter with { InCombat = false, TerritoryId = 5678 });
        Tick();
        Assert.Null(service.PartyPositionOverride);
        Assert.Equal(PartyPosition.D4, service.PartyPosition);

        // 清除持久化职业偏好后恢复内置默认。
        service.SetPreferredPartyPosition(JobId.Paladin, null);
        Assert.False(service.HasCustomPreferredPartyPosition(JobId.Paladin));
        Assert.Equal(PartyPosition.ST, service.GetPreferredPartyPosition(JobId.Paladin));
    }

    [Fact]
    public void ForPositionsCompilesExtractsAndRejectsEmptyOrNoneFilter()
    {
        using var cache = new TemporaryDirectory();
        var goodSource = new TimelineScriptSource("scripts/PosGood.cs", Path.Combine(cache.Path, "PosGood.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TimelineScripts;

            public sealed class PosGoodScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.AtPhaseTime("global", 1_000, 2_000)
                        .ForPositions(PartyPosition.MT)
                        .Note("MT Reprisal")
                        .UseCommand("mit.party.reprisal");
                    plan.AtPhaseTime("global", 1_000, 2_000)
                        .ForPositions(PartyPositionMask.Healers)
                        .Run(CheckPartyPos);
                }

                private static void CheckPartyPos(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    if (ctx.PartyPosition == PartyPosition.H1 && frame.IsPartyPositionIn(PartyPositionMask.Healers))
                        ctx.InvokeCommand("mit.party.temperance");
                }
            }
            """);

        var goodCompile = TimelineScriptCompiler.CompileOrLoadFromCache([goodSource], cache.Path, bypassCache: true, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(goodCompile.Success, string.Join("\n", goodCompile.Diagnostics.Select(static d => d.Message)));
        try
        {
            var extracted = TimelineScriptPlanExtractor.Extract(goodCompile.Compiled!, encounterSchedule: null);
            Assert.True(extracted.Success, string.Join("\n", extracted.Diagnostics.Select(static d => d.Message)));
            Assert.Equal(2, extracted.Plan!.Watches.Count);
            Assert.Equal(PartyPositionMask.MT, extracted.Plan.Watches[0].AllowedPositions);
            Assert.Equal(PartyPositionMask.Healers, extracted.Plan.Watches[1].AllowedPositions);
        }
        finally
        {
            goodCompile.Compiled?.Dispose();
        }

        var badSource = new TimelineScriptSource("scripts/PosBad.cs", Path.Combine(cache.Path, "PosBad.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TimelineScripts;

            public sealed class PosBadScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.AtPhaseTime("global", 1_000, 2_000)
                        .ForPositions(PartyPosition.None)
                        .UseCommand("mit.party.reprisal");
                }
            }
            """);

        var badCompile = TimelineScriptCompiler.CompileOrLoadFromCache([badSource], cache.Path, bypassCache: true, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(badCompile.Success, string.Join("\n", badCompile.Diagnostics.Select(static d => d.Message)));
        try
        {
            var extracted = TimelineScriptPlanExtractor.Extract(badCompile.Compiled!, encounterSchedule: null);
            Assert.False(extracted.Success);
            Assert.Contains(extracted.Diagnostics, static d => d.Code == "TLPL013");
        }
        finally
        {
            badCompile.Compiled?.Dispose();
        }
    }

    [Fact]
    public void InterpreterAndScriptHostSupportLivePositionSwitchOccurrencePreservationAndPollCancellation()
    {
        using var cache = new TemporaryDirectory();
        var source = new TimelineScriptSource("scripts/PosRuntime.cs", Path.Combine(cache.Path, "PosRuntime.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TimelineScripts;

            public sealed class PosRuntimeScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.DeclareInt("seenPos", 0);
                    plan.DeclareInt("pollTicks", 0);

                    plan.AtPhaseTime("global", 0, 5_000)
                        .ForPositions(PartyPosition.ST)
                        .UseCommand("cmd.st_window");

                    plan.OnBossCast("global", 9001, TimelineCastStage.Start, occurrence: 2)
                        .ForPositions(PartyPosition.ST)
                        .UseCommand("cmd.st_cast2");

                    plan.OnPhaseFrame("global")
                        .ForPositions(PartyPosition.MT)
                        .Poll(PollMtOnly);

                    plan.OnPhaseFrame("global")
                        .Run(RecordPosition);
                }

                private static bool PollMtOnly(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    ctx.SetInt("pollTicks", ctx.GetInt("pollTicks") + 1);
                    return false;
                }

                private static void RecordPosition(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    ctx.SetInt("seenPos", (long)ctx.PartyPosition);
                }
            }
            """);

        var compile = TimelineScriptCompiler.CompileOrLoadFromCache([source], cache.Path, bypassCache: true, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join("\n", compile.Diagnostics.Select(static d => d.Message)));
        using var compiled = compile.Compiled!;

        var extracted = TimelineScriptPlanExtractor.Extract(compiled, encounterSchedule: null);
        Assert.True(extracted.Success, string.Join("\n", extracted.Diagnostics.Select(static d => d.Message)));

        var session = PackageSessionKey.Create("party-pos-test");
        var interpreter = new TimelineInterpreter();
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(session, Schedule: null, JobPlan: extracted.Plan, CompiledScript: compiled), session));

        using var scriptHost = new TimelineScriptHost(
            compiled,
            extracted.Plan,
            schedule: null,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(StringComparer.Ordinal) { "cmd.st_window", "cmd.st_cast2" },
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal));

        // 第 1 帧：MT，发生第 1 次 Boss 读条（不应触发 ST 窗口与 cast2，但应计入 occurrence 且 MT poll 计数 = 1）。
        var frame1 = MakeFrame(1_000, PartyPosition.MT, bossCastActionId: 9001);
        interpreter.Tick(in frame1, facts: null, scriptHost);
        var dispatched1 = interpreter.DrainDispatched();
        Assert.Equal(0, dispatched1.Length);
        Assert.Equal((long)PartyPosition.MT, scriptHost.Variables["seenPos"].Int64);
        Assert.Equal(1L, scriptHost.Variables["pollTicks"].Int64);

        // 第 2 帧：战斗中临时切为 ST 且无读条 -> ST 窗口立即触发，MT poll 停止递增，ctx.PartyPosition 变为 ST。
        var frame2 = MakeFrame(1_500, PartyPosition.ST, bossCastActionId: 0);
        interpreter.Tick(in frame2, facts: null, scriptHost);
        var dispatched2 = interpreter.DrainDispatched();
        Assert.Equal(1, dispatched2.Length);
        Assert.Equal("cmd.st_window", Assert.IsType<NamedCommandInvocationAction>(dispatched2[0]).Name);
        Assert.Equal((long)PartyPosition.ST, scriptHost.Variables["seenPos"].Int64);
        Assert.Equal(1L, scriptHost.Variables["pollTicks"].Int64);

        // 第 3 帧：ST 下出现第 2 次 Boss 读条 -> 正确命中 occurrence: 2 并派发 cmd.st_cast2。
        var frame3 = MakeFrame(2_000, PartyPosition.ST, bossCastActionId: 9001);
        interpreter.Tick(in frame3, facts: null, scriptHost);
        var dispatched3 = interpreter.DrainDispatched();
        Assert.Equal(1, dispatched3.Length);
        Assert.Equal("cmd.st_cast2", Assert.IsType<NamedCommandInvocationAction>(dispatched3[0]).Name);
    }

    private static CombatFrame MakeFrame(long sampledAtMs, PartyPosition position, uint bossCastActionId)
    {
        var entities = bossCastActionId == 0
            ? ReadOnlyMemory<EntitySnapshot>.Empty
            : new[]
            {
                new EntitySnapshot(
                    ObjectId: 10,
                    DataId: 100,
                    Category: CombatEntityCategory.Hostile,
                    PositionYalms: null,
                    HitboxRadiusYalms: 3f,
                    FacingRadians: 0f,
                    IsMoving: false,
                    IsCasting: true,
                    CastActionId: bossCastActionId,
                    CastRemainingMs: 2_500,
                    IsTargetable: true,
                    IsHostile: true,
                    IsDead: false,
                    InCombat: true,
                    CurrentHp: 1_000_000,
                    MaxHp: 1_000_000,
                    CurrentMp: 0,
                    MaxMp: 0,
                    CurrentTargetObjectId: 1)
                {
                    IsBoss = true,
                },
            };

        return new CombatFrame(
            new CombatFrameHeader(sampledAtMs, TerritoryId: 1234, RuntimeSessionId: 1),
            new PlayerSnapshot(1, JobId.Paladin, 100, null, 0f, 100_000, 100_000, 10_000, 10_000, InCombat: true)
            {
                Role = JobRole.Tank,
                PartyPosition = position,
            },
            new CurrentTargetSnapshot(10),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            entities,
            ReadOnlyMemory<StatusSnapshot>.Empty,
            JobGauge: null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            new EncounterSnapshot(InCombat: true, CombatElapsedMs: sampledAtMs - 1_000, CountdownRemainingMs: null, TerritoryId: 1234, ContentId: 1, DutyState: DutyState.InProgress, WeatherId: 0, IsPvp: false, IsHighEndDuty: true, IsLevelSynced: false, SyncedLevel: null),
            default,
            default,
            default,
            default,
            default);
    }

    [Fact]
    public void EchoChatMessageOverridesPartyPositionWithoutChangingJobPreferenceAndIgnoresInvalidOrNonEchoMessages()
    {
        using var dir = new TemporaryDirectory();
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Paladin, Role = JobRole.Tank });
        using var host = new MockDalamudHost(world, dir.Path);
        var chatGui = new RecordingChatGui();
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        services.AddSingleton<IChatGui>(chatGui);

        using var provider = services.BuildServiceProvider();
        var moduleManager = provider.GetRequiredService<ModuleManager>();
        foreach (var module in provider.GetServices<IModule>())
            moduleManager.Register(module);
        moduleManager.Initialize();

        var combatModule = Assert.Single(moduleManager.Modules.OfType<CombatRoutineModule>());
        var combat = provider.GetRequiredService<ICombatRoutineService>();
        var loc = provider.GetRequiredService<ILocalization>();

        Assert.True(combatModule.WantsChatMessage((int)XivChatType.NPCDialogue));
        Assert.True(combatModule.WantsChatMessage((int)XivChatType.NPCDialogueAnnouncements));
        Assert.True(combatModule.WantsChatMessage((int)XivChatType.Echo));
        Assert.False(combatModule.WantsChatMessage((int)XivChatType.Say));
        Assert.False(combatModule.WantsChatMessage((int)XivChatType.Party));
        Assert.False(CombatRoutineModule.IsNpcDialogueChatType((int)XivChatType.Echo));

        // 1. /e MT 仅临时覆盖本场站位，不修改职业偏好，并输出确认消息；回显不递归。
        chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.Echo, "MT"));
        Assert.Equal(PartyPosition.MT, combat.PartyPositionOverride);
        Assert.Equal(PartyPosition.MT, combat.PartyPosition);
        Assert.False(combat.HasCustomPreferredPartyPosition(JobId.Paladin));
        Assert.Equal(PartyPosition.ST, combat.GetPreferredPartyPosition(JobId.Paladin));
        var confirmMsg = loc.Translate("command.pos_set", "MT");
        Assert.Single(chatGui.Messages);
        Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {confirmMsg}", chatGui.Messages[0]);

        chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.Echo, chatGui.Messages[0]));
        Assert.Single(chatGui.Messages);

        // 2. 支持小写与首尾空白，仍不修改职业偏好。
        chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.Echo, "h1"));
        Assert.Equal(PartyPosition.H1, combat.PartyPositionOverride);
        Assert.Equal(PartyPosition.H1, combat.PartyPosition);
        Assert.False(combat.HasCustomPreferredPartyPosition(JobId.Paladin));
        Assert.Equal(2, chatGui.Messages.Count);

        chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.Echo, " d2 "));
        Assert.Equal(PartyPosition.D2, combat.PartyPositionOverride);
        Assert.Equal(PartyPosition.D2, combat.PartyPosition);
        Assert.False(combat.HasCustomPreferredPartyPosition(JobId.Paladin));
        Assert.Equal(3, chatGui.Messages.Count);

        // 3. 已有自定义职业偏好时再发 /e MT：只更新临时覆盖，清除覆盖后恢复原偏好。
        combat.SetPreferredPartyPosition(JobId.Paladin, PartyPosition.H2);
        chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.Echo, "MT"));
        Assert.Equal(PartyPosition.MT, combat.PartyPositionOverride);
        Assert.Equal(PartyPosition.MT, combat.PartyPosition);
        Assert.Equal(PartyPosition.H2, combat.GetPreferredPartyPosition(JobId.Paladin));
        Assert.Equal(4, chatGui.Messages.Count);

        combat.PartyPositionOverride = null;
        Assert.Equal(PartyPosition.H2, combat.PartyPosition);

        // 4. 非 Echo 频道不改临时覆盖也不输出确认消息。
        var msgCountBeforeNonEcho = chatGui.Messages.Count;
        chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.Say, "H1"));
        chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.Party, "H2"));
        chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.NPCDialogue, "D3"));
        Assert.Null(combat.PartyPositionOverride);
        Assert.Equal(PartyPosition.H2, combat.GetPreferredPartyPosition(JobId.Paladin));
        Assert.Equal(msgCountBeforeNonEcho, chatGui.Messages.Count);

        // 5. Echo 频道无关或非法内容完全忽略。
        string[] invalidEchoes = ["hello", "MT 1", "D5", "reset", ""];
        foreach (var text in invalidEchoes)
            chatGui.RaiseChatMessage(new TestChatMessage(XivChatType.Echo, text));
        Assert.Null(combat.PartyPositionOverride);
        Assert.Equal(PartyPosition.H2, combat.GetPreferredPartyPosition(JobId.Paladin));
        Assert.Equal(msgCountBeforeNonEcho, chatGui.Messages.Count);
    }

    private sealed class RecordingChatGui : MockChatGui, IChatGui
    {
        public List<string> Messages { get; } = [];

        void IChatGui.Print(SeString message, string? messageTag, ushort? tagColor) =>
            Messages.Add(message.TextValue);

        void IChatGui.Print(string message, string? messageTag, ushort? tagColor) =>
            Messages.Add(message);

        void IChatGui.PrintError(SeString message, string? messageTag, ushort? tagColor) =>
            Messages.Add(message.TextValue);

        void IChatGui.PrintError(string message, string? messageTag, ushort? tagColor) =>
            Messages.Add(message);
    }

    private sealed class TestChatMessage : IHandleableChatMessage
    {
        private readonly ReadOnlySeString _originalMessage;
        private SeString _sender = SeString.Empty;
        private SeString _message;

        public TestChatMessage(XivChatType logKind, string text)
        {
            LogKind = logKind;
            _originalMessage = new ReadOnlySeString(text);
            _message = new SeStringBuilder().AddText(text).Build();
        }

        public XivChatType LogKind { get; }
        public XivChatRelationKind SourceKind => XivChatRelationKind.None;
        public XivChatRelationKind TargetKind => XivChatRelationKind.None;
        public ReadOnlySeString OriginalSender => default;
        public ReadOnlySeString OriginalMessage => _originalMessage;

        public SeString Sender
        {
            get => _sender;
            set
            {
                _sender = value;
                SenderModified = true;
            }
        }

        public SeString Message
        {
            get => _message;
            set
            {
                _message = value;
                MessageModified = true;
            }
        }

        public bool SenderModified { get; private set; }
        public bool MessageModified { get; private set; }
        public int Timestamp => 0;
        public bool IsHandled { get; private set; }
        public void PreventOriginal() => IsHandled = true;
    }

    private sealed class NoOpDispatcher : IBindingDispatcher
    {
        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
            => new(BindingDispatchOutcome.Accepted);

        public BindingDispatchResult Dispatch(PriorityRequestTemplate template, InvocationKind sourceKind, string sourceKey, PackageSessionKey? sessionKey = null)
            => new(BindingDispatchOutcome.Accepted);
    }

    private sealed class NoOpHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> EmptyKeys = [];

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: EmptyKeys, Control: false, Shift: false, Alt: false);
    }
}
