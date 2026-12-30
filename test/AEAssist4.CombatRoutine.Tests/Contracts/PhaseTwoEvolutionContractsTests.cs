using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 契约扩展回归测试：验证 <see cref="AcrTimelineApiDocument"/> 确定性输出与
/// <see cref="Rotation.Freeze"/> / <see cref="RotationUiService.CreateSession"/> 对新增作者契约的校验保留。
/// </summary>
public sealed class PhaseTwoEvolutionContractsTests
{
    [Theory]
    [InlineData(ActionKind.Gcd, ActionTargetCompatibility.Hostile, false, true)]
    [InlineData(ActionKind.Gcd, ActionTargetCompatibility.Self, false, true)]
    [InlineData(ActionKind.Ogcd, ActionTargetCompatibility.Hostile, false, true)]
    [InlineData(ActionKind.Ogcd, ActionTargetCompatibility.Self, false, true)]
    [InlineData(ActionKind.Gcd, ActionTargetCompatibility.Hostile, true, false)]
    [InlineData(ActionKind.Ogcd, ActionTargetCompatibility.Self, true, false)]
    [InlineData(ActionKind.Gcd, ActionTargetCompatibility.Ground, false, false)]
    [InlineData(ActionKind.Ogcd, ActionTargetCompatibility.Friendly, false, false)]
    [InlineData(ActionKind.Item, ActionTargetCompatibility.Self, false, false)]
    public void ExactActionIdRequiresHostileOrSelfCombatActionWithoutReplacement(
        ActionKind kind, ActionTargetCompatibility target, bool replacement, bool valid)
    {
        var entry = new ActionCatalogEntry(new("exact"), kind, 123, target, replacement);
        Assert.False(entry.RequiresExactActionId);
        ValidateCatalog([entry with { RequiresExactActionId = true }], valid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AliasesOfTheSameActionMustAgreeOnExactId(bool exactAlias)
    {
        var entry = new ActionCatalogEntry(new("exact"), ActionKind.Gcd, 123, ActionTargetCompatibility.Hostile, false)
        {
            RequiresExactActionId = true,
        };
        ValidateCatalog([entry, entry with { Key = new("alias"), RequiresExactActionId = exactAlias }], exactAlias);
    }

    private static void ValidateCatalog(ActionCatalogEntry[] entries, bool valid)
    {
        var identity = new RotationIdentity(new PackageId("pkg"), new RotationId("rot"));
        var metadata = new RotationMetadata(identity, "Test", "Author", [JobId.BlackMage], 1, 100, "Combat",
            ActionCatalog: new ActionCatalog(entries));
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("test");
        var callbacks = new PackageCallbackMap { Resolvers = [], Commands = [], Plans = [] };
        using var proxy = new PackageRotationProxy(registry, session, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var loaded = new LoadedRotation("pkg", "pkg.dll", proxy, null!, identity, session);

        if (valid)
        {
            RotationCandidateValidator.ValidateDeclaredActions([loaded]);
            return;
        }

        var error = Assert.Throws<RotationCandidateValidator.CandidateException>(
            () => RotationCandidateValidator.ValidateDeclaredActions([loaded]));
        Assert.Equal(PackageResultReason.InvalidDefinition, error.Reason);
    }

    [Fact]
    public void ApiDocumentToMarkdownAndToJsonAreDeterministicAcrossDeclarationOrders()
    {
        var packageId = new PackageId("pkg.demo");
        var infoA = new RotationInfo(new RotationId("demo.brd"), "Demo Bard", "Author", [JobId.Warrior, JobId.Bard], 90, 100);
        var infoB = new RotationInfo(new RotationId("demo.brd"), "Demo Bard", "Author", [JobId.Bard, JobId.Warrior], 90, 100);

        var cmdNoArgs = new CommandSpec("Trigger simple buff.", Category: "utility");
        var cmdSingle = new CommandSpec(
            "Apply party mitigation.",
            Category: "mitigation",
            Parameters:
            [
                new CommandParameterSpec("target", TimelineValueKind.Utf8String, Required: true, AllowedValues: ["party", "self"], Description: "Target scope")
            ],
            UsageExample: "context.InvokeCommand(\"mit.party\", \"target\", TimelineValue.FromUtf8String(\"party\"));");
        var cmdMulti = new CommandSpec(
            "Suppress burst for a window.",
            Category: "burst",
            Parameters:
            [
                new CommandParameterSpec("durationMs", TimelineValueKind.DurationMs, Required: true, DefaultValue: TimelineValue.FromDurationMs(5000)),
                new CommandParameterSpec("reason", TimelineValueKind.Utf8String, Required: false, DefaultValue: TimelineValue.FromUtf8String("downtime"))
            ]);

        var rotA = Contracts.Rotation.Create()
            .ActionCatalog(new ActionCatalog([
                new ActionCatalogEntry(new("zeta-shot"), ActionKind.Gcd, 2, ActionTargetCompatibility.Hostile, false),
                new ActionCatalogEntry(new("alpha-shot"), ActionKind.Gcd, 1, ActionTargetCompatibility.Hostile, false),
            ]))
            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .Command("z.simple", (_, _) => NamedCommandResult.Completed, cmdNoArgs)
            .Command("b.mit", (_, _) => NamedCommandResult.Completed, cmdSingle)
            .Command("a.suppress", (_, _) => NamedCommandResult.Completed, cmdMulti)
            .Facts(
                new RotationFactDeclaration("z_fact", RotationFactKind.Int64) { Summary = "Second fact" },
                new RotationFactDeclaration("a_fact", RotationFactKind.Bool) { Summary = "First fact" })
            .Ui(new RotationUi(
                [new UiControl("toggle_a", "loc.a", UiControlKind.Toggle, SettingValue.FromBool(true)) { ShortLabelKey = "loc.a.short" }],
                [],
                [
                    new RotationHotkey("hk.z", "loc.hkz", new HotkeyChord(VirtualKeys.VK_1), new Binding(BindingKind.Command, "z.simple")),
                    new RotationHotkey("hk.a", "loc.hka", new HotkeyChord(VirtualKeys.VK_2), new Binding(BindingKind.Mutation, "mut.a")),
                ],
                Mutations:
                [
                    new NamedSettingMutation("mut.z", "toggle_a", SettingValue.FromBool(false)) { Summary = "Disable A" },
                    new NamedSettingMutation("mut.a", "toggle_a", SettingValue.FromBool(true)) { Summary = "Enable A" },
                ]))
            .Freeze();

        var rotB = Contracts.Rotation.Create()
            .ActionCatalog(new ActionCatalog([
                new ActionCatalogEntry(new("alpha-shot"), ActionKind.Gcd, 1, ActionTargetCompatibility.Hostile, false),
                new ActionCatalogEntry(new("zeta-shot"), ActionKind.Gcd, 2, ActionTargetCompatibility.Hostile, false),
            ]))
            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .Command("a.suppress", (_, _) => NamedCommandResult.Completed, cmdMulti)
            .Command("b.mit", (_, _) => NamedCommandResult.Completed, cmdSingle)
            .Command("z.simple", (_, _) => NamedCommandResult.Completed, cmdNoArgs)
            .Facts(
                new RotationFactDeclaration("a_fact", RotationFactKind.Bool) { Summary = "First fact" },
                new RotationFactDeclaration("z_fact", RotationFactKind.Int64) { Summary = "Second fact" })
            .Ui(new RotationUi(
                [new UiControl("toggle_a", "loc.a", UiControlKind.Toggle, SettingValue.FromBool(true)) { ShortLabelKey = "loc.a.short" }],
                [],
                [
                    new RotationHotkey("hk.a", "loc.hka", new HotkeyChord(VirtualKeys.VK_2), new Binding(BindingKind.Mutation, "mut.a")),
                    new RotationHotkey("hk.z", "loc.hkz", new HotkeyChord(VirtualKeys.VK_1), new Binding(BindingKind.Command, "z.simple")),
                ],
                Mutations:
                [
                    new NamedSettingMutation("mut.a", "toggle_a", SettingValue.FromBool(true)) { Summary = "Enable A" },
                    new NamedSettingMutation("mut.z", "toggle_a", SettingValue.FromBool(false)) { Summary = "Disable A" },
                ]))
            .Freeze();

        var docA = AcrTimelineApiDocument.FromFrozenRotation(packageId, infoA, rotA, ["SoulVoice", "ActiveSong"]);
        var docB = AcrTimelineApiDocument.FromFrozenRotation(packageId, infoB, rotB, ["ActiveSong", "SoulVoice"]);

        var mdA = docA.ToMarkdown();
        var mdB = docB.ToMarkdown();
        var jsonA = docA.ToJson();
        var jsonB = docB.ToJson();

        Assert.Equal(mdA, mdB);
        Assert.Equal(jsonA, jsonB);

        // 验证 Markdown 关键段落与可复制 C# 片段。
        Assert.Contains("## Minimal `ITimelineJobScript` Template", mdA);
        Assert.Contains("### Category: `burst`", mdA);
        Assert.Contains("### Category: `mitigation`", mdA);
        Assert.Contains("### Category: `utility`", mdA);
        Assert.Contains("context.InvokeCommand(\"z.simple\");", mdA);
        Assert.Contains("context.InvokeCommand(\"b.mit\", \"target\", TimelineValue.FromUtf8String(\"party\"));", mdA);
        Assert.Contains("context.InvokeCommand(\"a.suppress\", (\"durationMs\", TimelineValue.FromDurationMs(5000)), (\"reason\", TimelineValue.FromUtf8String(\"downtime\")));", mdA);
        Assert.Contains("context.TryGetFact(\"a_fact\", out var value)", mdA);
        Assert.Contains("- `ActiveSong`", mdA);
        Assert.Contains("- `SoulVoice`", mdA);
        Assert.Contains("`burst.on`", mdA);
        Assert.Contains("`burst.off`", mdA);
        Assert.Contains("`interrupt.on`", mdA);
        Assert.Contains("`interrupt.off`", mdA);
        Assert.Contains("`aoe.on`", mdA);
        Assert.Contains("`aoe.off`", mdA);
        Assert.Contains("`host.sprint`", mdA);
        Assert.Contains("`host.potion`", mdA);
        Assert.Contains("`host.face.away`", mdA);
        Assert.Contains("`hk.a`", mdA);
        Assert.Contains("- `alpha-shot`", mdA);

        // 验证 JSON 可解析且结构完整。
        using var parsed = JsonDocument.Parse(jsonA);
        Assert.Equal("pkg.demo", parsed.RootElement.GetProperty("packageId").GetString());
        Assert.Equal("demo.brd", parsed.RootElement.GetProperty("rotationId").GetString());
        Assert.Equal(6, parsed.RootElement.GetProperty("commands").GetArrayLength());
        Assert.Equal(2, parsed.RootElement.GetProperty("facts").GetArrayLength());
        Assert.Equal(8, parsed.RootElement.GetProperty("mutations").GetArrayLength());
    }

    [Fact]
    public void CommandSpecValidationRejectsMalformedSpecsAtFreeze()
    {
        // 空白 Summary 拒绝。
        Assert.Throws<InvalidOperationException>(() =>
            Contracts.Rotation.Create()
                .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
                .Command("cmd", (_, _) => NamedCommandResult.Completed, new CommandSpec("   "))
                .Freeze());

        // 重复参数名拒绝。
        Assert.Throws<InvalidOperationException>(() =>
            Contracts.Rotation.Create()
                .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
                .Command("cmd", (_, _) => NamedCommandResult.Completed, new CommandSpec(
                    "ok",
                    Parameters:
                    [
                        new CommandParameterSpec("p", TimelineValueKind.Bool),
                        new CommandParameterSpec("p", TimelineValueKind.Int64),
                    ]))
                .Freeze());

        // DefaultValue 类型不匹配拒绝。
        Assert.Throws<InvalidOperationException>(() =>
            Contracts.Rotation.Create()
                .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
                .Command("cmd", (_, _) => NamedCommandResult.Completed, new CommandSpec(
                    "ok",
                    Parameters:
                    [
                        new CommandParameterSpec("p", TimelineValueKind.Int64, Required: false, DefaultValue: TimelineValue.FromBool(true)),
                    ]))
                .Freeze());

        // DefaultValue 不在 AllowedValues 白名单内拒绝。
        Assert.Throws<InvalidOperationException>(() =>
            Contracts.Rotation.Create()
                .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
                .Command("cmd", (_, _) => NamedCommandResult.Completed, new CommandSpec(
                    "ok",
                    Parameters:
                    [
                        new CommandParameterSpec("mode", TimelineValueKind.Utf8String, Required: false, DefaultValue: TimelineValue.FromUtf8String("bad"), AllowedValues: ["fast", "safe"]),
                    ]))
                .Freeze());
    }

    [Fact]
    public void StandalonePanelsValidateAndPropagateThroughFreezeAndMetadata()
    {
        var panel1 = new TestStandalonePanel("panel.one", "loc.panel.one", DefaultOpen: true, DefaultPoppedOut: false);
        var panel2 = new TestStandalonePanel("panel.two", "loc.panel.two", DefaultOpen: false, DefaultPoppedOut: true);

        Assert.Throws<ArgumentException>(() =>
            Contracts.Rotation.Create().StandalonePanels(new TestStandalonePanel(" ", "loc.title", false, false)));
        Assert.Throws<ArgumentException>(() =>
            Contracts.Rotation.Create().StandalonePanels(new TestStandalonePanel("panel.dup", " ", false, false)));
        Assert.Throws<ArgumentException>(() =>
            Contracts.Rotation.Create().StandalonePanels(panel1, new TestStandalonePanel("panel.one", "loc.other", false, false)));

        var frozen = Contracts.Rotation.Create()
            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .StandalonePanels(panel1, panel2)
            .Freeze();

        Assert.Equal(2, frozen.StandalonePanels.Count);
        Assert.Equal("panel.one", frozen.StandalonePanels[0].PanelKey);
        Assert.True(frozen.StandalonePanels[1].DefaultPoppedOut);

        var metadata = new RotationMetadata(
            new RotationIdentity(new("pkg"), new("rot")),
            "Test",
            "Author",
            [JobId.Bard],
            1,
            100,
            "Combat")
        {
            StandalonePanels = frozen.StandalonePanels,
        };
        Assert.Equal(2, metadata.StandalonePanels.Count);
        Assert.Empty(new RotationMetadata(new RotationIdentity(new("pkg"), new("rot")), "Test", "Author", [JobId.Bard], 1, 100, "Combat").StandalonePanels);

        frozen.ClearDelegates();
        Assert.Empty(frozen.StandalonePanels);
    }

    [Fact]
    public async Task ChangelogAndShortLabelKeyValidateAtFreezeAndSurviveUiSessionFreeze()
    {
        // 空白 ShortLabelKey 与空白 Changelog 字段在 Rotation.Freeze 被拒绝。
        Assert.Throws<InvalidOperationException>(() =>
            Contracts.Rotation.Create()
                .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
                .Ui(new RotationUi([new UiControl("k", "loc.k", UiControlKind.Toggle, SettingValue.FromBool(true)) { ShortLabelKey = " " }], [], []))
                .Freeze());

        Assert.Throws<InvalidOperationException>(() =>
            Contracts.Rotation.Create()
                .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
                .Ui(new RotationUi([], [], []) { Changelog = [new RotationChangelogEntry("1.0.0", "2026-12-01", " ", ["item1"])] })
                .Freeze());

        var ui = new RotationUi(
            [new UiControl("toggle_burst", "loc.burst", UiControlKind.Toggle, SettingValue.FromBool(true)) { ShortLabelKey = "loc.burst.short" }],
            [],
            [])
        {
            Changelog = [new RotationChangelogEntry("2.0.0", "2026-12-11", "loc.changelog.2_0_0", ["loc.changelog.2_0_0.1"])]
        };

        var frozenRotation = Contracts.Rotation.Create()
            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .Ui(ui)
            .Freeze();
        Assert.Equal("loc.burst.short", frozenRotation.Ui!.Controls[0].ShortLabelKey);
        Assert.Single(frozenRotation.Ui.Changelog);

        using var dir = new TemporaryDirectory();
        var service = new RotationUiService();
        var session = service.CreateSession(
            new RotationIdentity(new("pkg"), new("rot")),
            PackageSessionKey.Create("rot"),
            dir.Path,
            ui,
            new HashSet<string>(StringComparer.Ordinal));
        try
        {
            var frozenControl = Assert.Single(session.Definition.Controls);
            Assert.Equal("loc.burst.short", frozenControl.ShortLabelKey);
            var entry = Assert.Single(session.Definition.Changelog);
            Assert.Equal("2.0.0", entry.Version);
            Assert.Equal("2026-12-11", entry.Date);
            Assert.Equal("loc.changelog.2_0_0", entry.TitleKey);
            Assert.Equal(["loc.changelog.2_0_0.1"], entry.ItemKeys);
        }
        finally
        {
            session.Close();
            await session.DisposeAsync();
        }
    }

    private sealed class TestStandalonePanel(string panelKey, string titleKey, bool DefaultOpen, bool DefaultPoppedOut) : IAcrStandalonePanel
    {
        public string PanelKey { get; } = panelKey;
        public string TitleKey { get; } = titleKey;
        public bool DefaultOpen { get; } = DefaultOpen;
        public bool DefaultPoppedOut { get; } = DefaultPoppedOut;
        public void Draw(IAcrPanelContext context) { }
    }
}
