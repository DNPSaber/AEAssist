using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 标点侧信道编解码、进本开圈错峰自动查询与多端状态机回归测试。
/// </summary>
public sealed class WaymarkPeerDiscoveryTests
{
    [Fact]
    public void EncodeAndDecodeRoundTripsAcrossCoordinatesSlotsFlagsAndNonces()
    {
        FieldMarkerState[] samples =
        [
            new(true, 100_000, 0, 100_000),
            new(true, 0, 0, 0),
            new(true, -12_345, 12_950, -99),
            new(true, 21_499, -5_001, 4_250),
        ];

        var flagValues = new[]
        {
            WaymarkPeerFlags.None,
            WaymarkPeerFlags.SupportsRestore,
            WaymarkPeerFlags.IsInitiator,
            WaymarkPeerFlags.SupportsRestore | WaymarkPeerFlags.IsInitiator,
        };

        for (var slot = 0; slot < IMemApiFieldMarkers.SlotCount; slot++)
        {
            foreach (var orig in samples)
            {
                foreach (var flags in flagValues)
                {
                    for (byte nonce = 0; nonce < 8; nonce++)
                    {
                        var encoded = WaymarkPeerCodec.Encode(slot, orig, flags, nonce);
                        Assert.True(encoded.Active);
                        // 毫米桶微调：各轴偏移严格小于 100mm（不存在 Z 轴整米塌陷）。
                        Assert.InRange(Math.Abs(encoded.XMm - orig.XMm), 0, 99);
                        Assert.InRange(Math.Abs(encoded.YMm - orig.YMm), 0, 99);
                        Assert.InRange(Math.Abs(encoded.ZMm - orig.ZMm), 0, 99);

                        Assert.True(WaymarkPeerCodec.TryDecode(slot, encoded, out var packet));
                        Assert.Equal(slot, packet.SlotIndex);
                        Assert.Equal(flags, packet.Flags);
                        Assert.Equal(nonce, packet.Nonce);
                    }
                }
            }
        }
    }

    [Fact]
    public void InactiveMarkerEncodesNearDefaultAltitudeAndDecodesCleanly()
    {
        var flags = WaymarkPeerFlags.IsInitiator | WaymarkPeerFlags.SupportsRestore;
        var encoded = WaymarkPeerCodec.Encode(2, new FieldMarkerState(false, 0, 0, 0), flags, nonce: 5);

        Assert.True(encoded.Active);
        Assert.InRange(encoded.XMm, WaymarkPeerCodec.InactiveBaseXMm, WaymarkPeerCodec.InactiveBaseXMm + 99);
        Assert.InRange(encoded.YMm, WaymarkPeerCodec.InactiveBaseYMm, WaymarkPeerCodec.InactiveBaseYMm + 99);
        Assert.InRange(encoded.ZMm, WaymarkPeerCodec.InactiveBaseZMm, WaymarkPeerCodec.InactiveBaseZMm + 99);

        Assert.True(WaymarkPeerCodec.TryDecode(2, encoded, out var packet));
        Assert.Equal(2, packet.SlotIndex);
        Assert.Equal(flags, packet.Flags);
        Assert.Equal((byte)5, packet.Nonce);
    }

    [Fact]
    public void EncodedCoordinatesNeverMatchAdvWmTwoDecimalPattern()
    {
        FieldMarkerState[] samples =
        [
            new(false, 0, 0, 0),
            new(true, 100_000, 0, 100_000),
            new(true, 0, 0, 0),
            new(true, -12_345, 12_950, -99),
            new(true, -50, -25, -1),
        ];

        var flagValues = new[]
        {
            WaymarkPeerFlags.None,
            WaymarkPeerFlags.SupportsRestore,
            WaymarkPeerFlags.IsInitiator,
            WaymarkPeerFlags.SupportsRestore | WaymarkPeerFlags.IsInitiator,
        };

        for (var slot = 0; slot < IMemApiFieldMarkers.SlotCount; slot++)
        {
            foreach (var orig in samples)
            {
                foreach (var flags in flagValues)
                {
                    for (byte nonce = 0; nonce < 8; nonce++)
                    {
                        var encoded = WaymarkPeerCodec.Encode(slot, orig, flags, nonce);
                        var formattedX = (encoded.XMm / 1000.0).ToString("F2", CultureInfo.InvariantCulture);
                        Assert.False(formattedX.EndsWith('1'), $"X={formattedX} must not end with '1'");
                        if (!orig.Active)
                            Assert.InRange(encoded.YMm, 100_500, 100_599);
                    }
                }
            }
        }
    }

    [Fact]
    public void TryDecodeRejectsTamperedCoordinatesAndSlotMismatch()
    {
        var encoded = WaymarkPeerCodec.Encode(3, new FieldMarkerState(true, 100_000, 12_950, 100_000), WaymarkPeerFlags.IsInitiator, nonce: 2);

        Assert.False(WaymarkPeerCodec.TryDecode(4, encoded, out _));
        Assert.False(WaymarkPeerCodec.TryDecode(3, encoded with { Active = false }, out _));
        Assert.False(WaymarkPeerCodec.TryDecode(3, encoded with { XMm = encoded.XMm + 1 }, out _));
        Assert.False(WaymarkPeerCodec.TryDecode(3, encoded with { YMm = encoded.YMm + 1 }, out _));
        Assert.False(WaymarkPeerCodec.TryDecode(3, encoded with { ZMm = encoded.ZMm + 1 }, out _));
    }

    [Fact]
    public void TryDecodeRejectsCleanFloorCoordinates()
    {
        FieldMarkerState[] cleanMarkers =
        [
            new(true, 100_000, 0, 100_000),
            new(true, 93_500, 0, 106_500),
            new(true, -12_500, 10_000, 25_000),
            new(true, 0, 0, 0),
        ];

        for (var slot = 0; slot < IMemApiFieldMarkers.SlotCount; slot++)
        {
            foreach (var marker in cleanMarkers)
                Assert.False(WaymarkPeerCodec.TryDecode(slot, marker, out _));
        }
    }

    [Fact]
    public void BuildShiftedPartySlotsAndSortedRankAreDeterministicAndRejectMoreThanEightMembers()
    {
        Span<uint> slotsA = stackalloc uint[8];
        Span<uint> slotsB = stackalloc uint[8];

        var countA = WaymarkPeerCodec.BuildShiftedPartySlots([0x10000003u, 0x10000001u, 0x10000001u, 0x10000002u], slotsA);
        var countB = WaymarkPeerCodec.BuildShiftedPartySlots([0x10000002u, 0x10000003u, 0x10000001u], slotsB);

        Assert.Equal(3, countA);
        Assert.Equal(3, countB);
        Assert.True(slotsA.SequenceEqual(slotsB));
        Assert.InRange(WaymarkPeerCodec.FindSlotForEntity(slotsA, 0x10000001u), 0, 7);
        Assert.InRange(WaymarkPeerCodec.FindSlotForEntity(slotsA, 0x10000002u), 0, 7);
        Assert.InRange(WaymarkPeerCodec.FindSlotForEntity(slotsA, 0x10000003u), 0, 7);

        Assert.Equal(0, WaymarkPeerCodec.GetSortedPartyRank([0x10000003u, 0x10000001u, 0x10000002u], 0x10000001u));
        Assert.Equal(1, WaymarkPeerCodec.GetSortedPartyRank([0x10000003u, 0x10000001u, 0x10000002u], 0x10000002u));
        Assert.Equal(2, WaymarkPeerCodec.GetSortedPartyRank([0x10000003u, 0x10000001u, 0x10000002u], 0x10000003u));
        Assert.Equal(-1, WaymarkPeerCodec.GetSortedPartyRank([0x10000001u], 0x10000099u));

        Span<uint> nine = [1, 2, 3, 4, 5, 6, 7, 8, 9];
        Assert.Equal(-1, WaymarkPeerCodec.BuildShiftedPartySlots(nine, slotsA));
        Assert.Equal(-1, WaymarkPeerCodec.GetSortedPartyRank(nine, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100_007)]
    [InlineData(-100_007)]
    [InlineData(100_099)]
    [InlineData(-12_301)]
    [InlineData(12_950)]
    public void MmToSafeFloatRoundTripsUnderTruncationAndRounding(int mm)
    {
        var f = MemApiFieldMarkers.MmToSafeFloat(mm);
        Assert.Equal(mm, (int)(f * 1000f));
        Assert.Equal(mm, (int)MathF.Round(f * 1000f));
    }

    [Fact]
    public void ManualQueryCollectsAllPartyPeersSilentlyForRespondersAndRestoresWaymarks()
    {
        var bus = new FakeFieldMarkerBus();
        FieldMarkerState[] initialFloor =
        [
            new(true, 100_000, 12_950, 90_000),
            new(false, 0, 0, 0),
            new(true, -12_345, 5_000, 100_000),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
            new(true, 110_000, 0, 110_000),
        ];
        bus.Seed(initialFloor);

        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster =
        [
            new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false),
            new(2, 0x10000002u, JobId.Warrior, 100, 15_000, 15_000, 5_000, 10_000, false),
            new(3, 0x10000003u, JobId.WhiteMage, 100, 10_000, 10_000, 5_000, 10_000, false),
        ];
        (ulong Id, string Name, JobId Job)[] names =
        [
            (0x10000001u, "Alpha", JobId.Bard),
            (0x10000002u, "Beta", JobId.Warrior),
            (0x10000003u, "Gamma", JobId.WhiteMage),
        ];

        using var alpha = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = false,
        });
        using var beta = CreatePeerClient(bus, clock, 0x10000002u, "Beta", JobId.Warrior, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = false,
        });
        using var gamma = CreatePeerClient(bus, clock, 0x10000003u, "Gamma", JobId.WhiteMage, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = false,
        });

        // 首帧建立基准，不触发动作。
        alpha.Tick();
        beta.Tick();
        gamma.Tick();
        Assert.Equal(0, bus.PlaceCount);

        // Alpha 手动触发查询。
        Assert.True(alpha.Service.StartQuery());
        Assert.Equal(1, bus.PlaceCount);

        // 轮询一帧：Beta 与 Gamma 均默认自动应答，Alpha 忽略自身问询回显。
        clock.Advance(50);
        alpha.Tick();
        beta.Tick();
        gamma.Tick();
        Assert.Equal(3, bus.PlaceCount);

        // 轮询下一帧：Alpha 收集 Beta 与 Gamma 的应答。
        clock.Advance(50);
        alpha.Tick();
        beta.Tick();
        gamma.Tick();
        Assert.Equal(3, bus.PlaceCount);

        // 推进超过窗口上限以完成结算并自动还原标点。
        clock.Advance(WaymarkPeerDiscoveryService.MaxWindowMs);
        alpha.Tick();
        beta.Tick();
        gamma.Tick();

        Assert.NotNull(alpha.Service.LastResult);
        Assert.Equal(2, alpha.Service.LastResult!.Peers.Count);
        Assert.Contains(alpha.Service.LastResult.Peers, p => p.EntityId == 0x10000002u && p.DisplayName.Contains("Beta", StringComparison.Ordinal));
        Assert.Contains(alpha.Service.LastResult.Peers, p => p.EntityId == 0x10000003u && p.DisplayName.Contains("Gamma", StringComparison.Ordinal));

        Assert.Equal(1, bus.PresetCount);
        Assert.True(bus.Snapshot().SequenceEqual(initialFloor));

        // 发起者本地聊天框输出“已发起”与最终结果（含职业图标 Payload）；被查询队友本地聊天框完全静默且无 LastResult。
        var alphaResultSe = Assert.Single(alpha.RawMessages, m => m.Payloads.OfType<IconPayload>().Any());
        Assert.Equal($"{HostChatFormatter.PrefixGlyphs} There are 2 AE user(s) fighting alongside you in the party:\n-  Beta\n-  Gamma", alphaResultSe.TextValue);
        Assert.Equal([BitmapFontIcon.Warrior, BitmapFontIcon.WhiteMage], alphaResultSe.Payloads.OfType<IconPayload>().Select(p => p.Icon).ToArray());
        Assert.Empty(beta.Messages);
        Assert.Empty(gamma.Messages);
        Assert.Null(beta.Service.LastResult);
        Assert.Null(gamma.Service.LastResult);
    }

    [Fact]
    public void AutoQueryOnDutyBarrierLiftStaggersInitiatorAvoidsStormAndPrintsForAutoQueryClientsOnly()
    {
        var bus = new FakeFieldMarkerBus();
        FieldMarkerState[] initialFloor =
        [
            new(true, 100_000, 12_950, 90_000),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
            new(false, 0, 0, 0),
        ];
        bus.Seed(initialFloor);

        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster =
        [
            new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false),
            new(2, 0x10000002u, JobId.Warrior, 100, 15_000, 15_000, 5_000, 10_000, false),
            new(3, 0x10000003u, JobId.WhiteMage, 100, 10_000, 10_000, 5_000, 10_000, false),
        ];
        (ulong Id, string Name, JobId Job)[] names =
        [
            (0x10000001u, "Alpha", JobId.Bard),
            (0x10000002u, "Beta", JobId.Warrior),
            (0x10000003u, "Gamma", JobId.WhiteMage),
        ];

        using var alpha = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = true,
        }, isDutyStarted: false);
        using var beta = CreatePeerClient(bus, clock, 0x10000002u, "Beta", JobId.Warrior, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = true,
        }, isDutyStarted: false);
        using var gamma = CreatePeerClient(bus, clock, 0x10000003u, "Gamma", JobId.WhiteMage, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = false,
        }, isDutyStarted: false);

        // 限制圈未解除：仅建立基准。
        alpha.Tick();
        beta.Tick();
        gamma.Tick();
        Assert.Equal(0, bus.PlaceCount);

        // 限制圈解除（false -> true）：按顺位进入错峰退避，不立即同帧发包。
        clock.Advance(50);
        SetDutyStarted(alpha.World, true);
        SetDutyStarted(beta.World, true);
        SetDutyStarted(gamma.World, true);
        alpha.Tick();
        beta.Tick();
        gamma.Tick();
        Assert.Equal(0, bus.PlaceCount);

        // 到达 rank 0 (Alpha) 的 300ms 窗口：仅 Alpha 发起 Ask。
        clock.Advance(WaymarkPeerDiscoveryService.AutoQueryBaseDelayMs);
        alpha.Tick();
        Assert.Equal(1, bus.PlaceCount);

        // 下一帧：Beta 搭便车取消自己的 Ask 并应答，Gamma 自动应答但不开启本地结算；全队共 3 次 Place（1 Ask + 2 Answer）。
        clock.Advance(50);
        beta.Tick();
        gamma.Tick();
        alpha.Tick();
        Assert.Equal(3, bus.PlaceCount);

        // 收集 Answer 报文。
        clock.Advance(50);
        alpha.Tick();
        beta.Tick();
        gamma.Tick();
        Assert.Equal(3, bus.PlaceCount);

        // 推进超过窗口上限：Alpha 和 Beta 均在各自本地打印结果，但仅 Alpha（唯一发起者）执行标点还原；Gamma 静默。
        clock.Advance(WaymarkPeerDiscoveryService.MaxWindowMs);
        alpha.Tick();
        beta.Tick();
        gamma.Tick();

        Assert.NotNull(alpha.Service.LastResult);
        Assert.Equal(2, alpha.Service.LastResult!.Peers.Count);
        Assert.Contains(alpha.Service.LastResult.Peers, p => p.EntityId == 0x10000002u);
        Assert.Contains(alpha.Service.LastResult.Peers, p => p.EntityId == 0x10000003u);
        var alphaResultSe = Assert.Single(alpha.RawMessages);
        Assert.Equal($"{HostChatFormatter.PrefixGlyphs} There are 2 AE user(s) fighting alongside you in the party:\n-  Beta\n-  Gamma", alphaResultSe.TextValue);
        Assert.Equal([BitmapFontIcon.Warrior, BitmapFontIcon.WhiteMage], alphaResultSe.Payloads.OfType<IconPayload>().Select(p => p.Icon).ToArray());

        Assert.NotNull(beta.Service.LastResult);
        Assert.Equal(2, beta.Service.LastResult!.Peers.Count);
        Assert.Contains(beta.Service.LastResult.Peers, p => p.EntityId == 0x10000001u);
        Assert.Contains(beta.Service.LastResult.Peers, p => p.EntityId == 0x10000003u);
        var betaResultSe = Assert.Single(beta.RawMessages);
        Assert.Equal($"{HostChatFormatter.PrefixGlyphs} There are 2 AE user(s) fighting alongside you in the party:\n-  Alpha\n-  Gamma", betaResultSe.TextValue);
        Assert.Equal([BitmapFontIcon.Bard, BitmapFontIcon.WhiteMage], betaResultSe.Payloads.OfType<IconPayload>().Select(p => p.Icon).ToArray());

        Assert.Equal("队伍中共有2名AE用户与你一同战斗", alpha.TranslateZh("waymark_peers.result_summary", 2));
        Assert.Equal("队伍中共有0名AE用户与你一同战斗", alpha.TranslateZh("waymark_peers.result_summary", 0));
        Assert.Equal("队伍中共有1名AE用户与你一同战斗：[Warrior] Beta", alpha.TranslateZh("waymark_peers.result_summary_with_peers", 1, "[Warrior] Beta"));
        Assert.Equal("队伍中共有2名AE用户与你一同战斗：\n- [Warrior] Beta\n- [WhiteMage] Gamma", alpha.TranslateZh("waymark_peers.result_summary_multiline", 2, "- [Warrior] Beta\n- [WhiteMage] Gamma"));

        var singlePeerSummary = alpha.Service.FormatResultSummary(new WaymarkPeerQueryResult(0, [new WaymarkPeerEntry(0x10000002u, "[Warrior] Beta")]));
        Assert.Equal("There are 1 AE user(s) fighting alongside you in the party: [Warrior] Beta", singlePeerSummary);
        var multiPeerSummary = alpha.Service.FormatResultSummary(alpha.Service.LastResult!);
        Assert.Equal("There are 2 AE user(s) fighting alongside you in the party:\n- [Warrior] Beta\n- [WhiteMage] Gamma", multiPeerSummary);

        Assert.Null(gamma.Service.LastResult);
        Assert.Empty(gamma.Messages);

        Assert.Equal(1, bus.PresetCount);
        Assert.True(bus.Snapshot().SequenceEqual(initialFloor));
    }

    [Fact]
    public void AutoQueryRunsOncePerDutyAndResetsAfterLeavingDuty()
    {
        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster = [new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false)];
        (ulong Id, string Name, JobId Job)[] names = [(0x10000001u, "Alpha", JobId.Bard)];

        using var alpha = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = true,
        }, isDutyStarted: false);

        alpha.Tick();
        SetDutyStarted(alpha.World, true);
        alpha.Tick();
        clock.Advance(WaymarkPeerDiscoveryService.AutoQueryBaseDelayMs);
        alpha.Tick();
        Assert.Equal(1, bus.PlaceCount);

        clock.Advance(WaymarkPeerDiscoveryService.MaxWindowMs);
        alpha.Tick();
        Assert.Equal(1, bus.PresetCount);
        Assert.NotNull(alpha.Service.LastResult);
        Assert.Empty(alpha.Service.LastResult!.Peers);
        Assert.Empty(alpha.Messages);

        // 同副本团灭重开（true -> false -> true）不应再次自动查询。
        SetDutyStarted(alpha.World, false);
        alpha.Tick();
        SetDutyStarted(alpha.World, true);
        alpha.Tick();
        clock.Advance(2_000);
        alpha.Tick();
        Assert.Equal(1, bus.PlaceCount);

        // 切出副本再重新进本：状态重置，开圈后再次自动查询。
        alpha.World.SetHeader(129, 2);
        alpha.World.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.None, InCombat = false, IsDutyStarted = null });
        alpha.Tick();

        alpha.World.SetHeader(1228, 3);
        alpha.World.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, InCombat = false, IsDutyStarted = false });
        alpha.Tick();

        SetDutyStarted(alpha.World, true);
        alpha.Tick();
        clock.Advance(WaymarkPeerDiscoveryService.QueryCooldownMs);
        alpha.Tick();
        Assert.Equal(2, bus.PlaceCount);
    }

    [Fact]
    public void AutoQuerySilentlyCancelsWhenCombatBeginsBeforeBackoff()
    {
        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster = [new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false)];
        (ulong Id, string Name, JobId Job)[] names = [(0x10000001u, "Alpha", JobId.Bard)];

        using var alpha = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = true,
        }, isDutyStarted: false);

        alpha.Tick();
        SetDutyStarted(alpha.World, true);
        alpha.Tick();

        // 开圈后 100ms 抢先开怪进战。
        clock.Advance(100);
        alpha.World.SetEncounter(alpha.World.Encounter with { InCombat = true });
        alpha.Tick();

        // 退避期满时静默取消，不发包也不输出错误红字。
        clock.Advance(1_000);
        alpha.Tick();

        Assert.Equal(0, bus.PlaceCount);
        Assert.Empty(alpha.Errors);
        Assert.Empty(alpha.Messages);
    }

    [Fact]
    public void ManualQueryPrintsZeroCountWhileAutoQueryStaysSilentWhenNoPeersRespond()
    {
        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster = [new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false)];
        (ulong Id, string Name, JobId Job)[] names = [(0x10000001u, "Alpha", JobId.Bard)];

        using var alpha = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = false,
        });

        alpha.Tick();
        Assert.True(alpha.Service.StartQuery());
        clock.Advance(WaymarkPeerDiscoveryService.MaxWindowMs);
        alpha.Tick();

        Assert.NotNull(alpha.Service.LastResult);
        Assert.Empty(alpha.Service.LastResult!.Peers);
        Assert.Contains($"{HostChatFormatter.PrefixGlyphs} There are 0 AE user(s) fighting alongside you in the party.", alpha.Messages);
    }

    [Fact]
    public void HostChatFormatterAddsColoredBoxedAePrefix()
    {
        var formatted = HostChatFormatter.Format("hello");

        Assert.Equal("\uE071\uE075 hello", formatted.TextValue);
        Assert.True(formatted.Payloads.Count >= 4);

        var startColor = Assert.IsType<UIForegroundPayload>(formatted.Payloads[0]);
        Assert.True(startColor.IsEnabled);
        Assert.Equal(HostChatFormatter.PrefixColorKey, startColor.ColorKey);

        var prefixText = Assert.IsType<TextPayload>(formatted.Payloads[1]);
        Assert.Equal(HostChatFormatter.PrefixGlyphs, prefixText.Text);

        var endColor = Assert.IsType<UIForegroundPayload>(formatted.Payloads[2]);
        Assert.False(endColor.IsEnabled);
        Assert.Equal(0, endColor.ColorKey);

        var body = string.Concat(formatted.Payloads.Skip(3).OfType<TextPayload>().Select(p => p.Text));
        Assert.Equal(" hello", body);
    }

    [Fact]
    public void AllJobsMapToDistinctBitmapFontIconsAndRichBodyFallsBackWhenUnknown()
    {
        var seen = new HashSet<BitmapFontIcon>();
        foreach (var job in Enum.GetValues<JobId>())
        {
            Assert.True(WaymarkPeerDiscoveryService.TryGetJobBitmapFontIcon((uint)job, out var icon), $"Missing icon mapping for {job}");
            Assert.NotEqual(BitmapFontIcon.None, icon);
            Assert.True(seen.Add(icon), $"Duplicate icon {icon} for {job}");
        }

        Assert.False(WaymarkPeerDiscoveryService.TryGetJobBitmapFontIcon(0, out var unknownIcon));
        Assert.Equal(BitmapFontIcon.None, unknownIcon);

        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster = [new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false)];
        (ulong Id, string Name, JobId Job)[] names = [(0x10000001u, "Alpha", JobId.Bard)];
        using var client = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, new WaymarkPeerDiscoverySettings());

        var singleRich = client.Service.FormatResultChatBody(new WaymarkPeerQueryResult(0, [
            new WaymarkPeerEntry(0x10000002u, "[Warrior] Beta", (uint)JobId.Warrior, "Beta"),
        ]));
        Assert.DoesNotContain("\n", singleRich.TextValue, StringComparison.Ordinal);
        Assert.Equal("There are 1 AE user(s) fighting alongside you in the party:  Beta", singleRich.TextValue);
        Assert.Equal(BitmapFontIcon.Warrior, Assert.Single(singleRich.Payloads.OfType<IconPayload>()).Icon);

        var fallbackRich = client.Service.FormatResultChatBody(new WaymarkPeerQueryResult(0, [
            new WaymarkPeerEntry(0x10000009u, "Unknown player", 0u, string.Empty),
        ]));
        Assert.Empty(fallbackRich.Payloads.OfType<IconPayload>());
        Assert.Equal("There are 1 AE user(s) fighting alongside you in the party: Unknown player", fallbackRich.TextValue);
    }

    [Fact]
    public void StartQueryRejectsInvalidStatesAndRespectsCooldown()
    {
        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(5_000);
        PartyMemberSnapshot[] roster = [new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false)];
        (ulong Id, string Name, JobId Job)[] names = [(0x10000001u, "Alpha", JobId.Bard)];

        using var client = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
        });

        // 1. 副本外拒绝。
        client.World.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.None, InCombat = false });
        Assert.False(client.Service.StartQuery());
        Assert.Equal(0, bus.PlaceCount);

        // 2. 战斗中拒绝。
        client.World.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, InCombat = true });
        Assert.False(client.Service.StartQuery());
        Assert.Equal(0, bus.PlaceCount);

        // 3. PvP 拒绝。
        client.World.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, InCombat = false, IsPvp = true });
        Assert.False(client.Service.StartQuery());
        Assert.Equal(0, bus.PlaceCount);

        // 4. 过图中拒绝。
        client.World.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, InCombat = false, IsBetweenAreas = true });
        Assert.False(client.Service.StartQuery());
        Assert.Equal(0, bus.PlaceCount);

        // 5. 未登录拒绝。
        client.World.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, InCombat = false });
        client.World.SetLoggedIn(false);
        Assert.False(client.Service.StartQuery());
        Assert.Equal(0, bus.PlaceCount);

        // 6. 正常发包后处于冷却内再次查询被拒绝，冷却结束后放行。
        client.World.SetLoggedIn(true);
        client.World.SetParty(roster);
        Assert.True(client.Service.StartQuery());
        Assert.Equal(1, bus.PlaceCount);
        Assert.False(client.Service.StartQuery());
        Assert.Equal(1, bus.PlaceCount);

        clock.Advance(WaymarkPeerDiscoveryService.QueryCooldownMs);
        Assert.True(client.Service.StartQuery());
        Assert.Equal(2, bus.PlaceCount);
    }

    [Fact]
    public void StartQueryRejectsMoreThanEightPartyMembers()
    {
        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(5_000);
        var world = new SimulatedCombatWorld();
        world.SetHeader(1228, 1);
        world.SetLoggedIn(true);
        world.SetPlayer(SimulatedPlayer.Default with { ObjectId = 0x10000001u, Name = "Alpha", Job = JobId.Bard });
        world.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, InCombat = false });

        var messages = new List<string>();
        var errors = new List<string>();
        var chatGui = CreateRecordingChatGui(messages, errors);
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton<IClock>(clock);
        services.AddSingleton<IMemApiFieldMarkers>(bus);
        services.AddSingleton(chatGui);
        services.AddSingleton<IPartyList>(CreateNineMemberPartyList());

        using var provider = services.BuildServiceProvider();
        var config = provider.GetRequiredService<Configuration>();
        config.UiLanguage = "en";
        config.WaymarkPeerDiscovery.Enabled = true;
        provider.GetRequiredService<ILocalization>().Reload();
        var service = provider.GetRequiredService<WaymarkPeerDiscoveryService>();

        Assert.False(service.StartQuery());
        Assert.Equal(0, bus.PlaceCount);
        Assert.Contains("8", Assert.Single(errors), StringComparison.Ordinal);
    }

    [Fact]
    public void TerritoryChangeResetsBaselineAndIgnoresPreExistingEncodedMarker()
    {
        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster =
        [
            new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false),
            new(2, 0x10000002u, JobId.Warrior, 100, 15_000, 15_000, 5_000, 10_000, false),
        ];
        (ulong Id, string Name, JobId Job)[] names =
        [
            (0x10000001u, "Alpha", JobId.Bard),
            (0x10000002u, "Beta", JobId.Warrior),
        ];

        using var client = CreatePeerClient(bus, clock, 0x10000002u, "Beta", JobId.Warrior, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
        });
        client.World.SetHeader(100, 1);
        client.Tick();

        // 切图到新区域 200，且新区域地上原本就残存一个合法 Ask 编码标点。
        var staleAsk = WaymarkPeerCodec.Encode(0, new FieldMarkerState(false, 0, 0, 0), WaymarkPeerFlags.IsInitiator, nonce: 1);
        bus.Place(0, staleAsk.XMm, staleAsk.YMm, staleAsk.ZMm);
        var placeCountBefore = bus.PlaceCount;

        client.World.SetHeader(200, 2);
        client.Tick();

        // 首帧仅建立新区域基准，不应自动应答旧残留。
        Assert.Equal(placeCountBefore, bus.PlaceCount);
        Assert.Null(client.Service.LastResult);
    }

    [Fact]
    public void DisabledDiscoveryIgnoresIncomingQueriesAndBlocksManualAndAutoQueries()
    {
        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster =
        [
            new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false),
            new(2, 0x10000002u, JobId.Warrior, 100, 15_000, 15_000, 5_000, 10_000, false),
        ];
        (ulong Id, string Name, JobId Job)[] names =
        [
            (0x10000001u, "Alpha", JobId.Bard),
            (0x10000002u, "Beta", JobId.Warrior),
        ];

        var betaSettings = new WaymarkPeerDiscoverySettings();
        Assert.False(betaSettings.Enabled);

        using var alpha = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = true,
        }, isDutyStarted: false);
        using var beta = CreatePeerClient(bus, clock, 0x10000002u, "Beta", JobId.Warrior, roster, names, betaSettings, isDutyStarted: false);

        alpha.Tick();
        beta.Tick();

        // 开圈后：Alpha 发起自动查询，关闭功能的 Beta 不发起、不应答、不收集。
        clock.Advance(50);
        SetDutyStarted(alpha.World, true);
        SetDutyStarted(beta.World, true);
        alpha.Tick();
        beta.Tick();
        clock.Advance(WaymarkPeerDiscoveryService.AutoQueryBaseDelayMs);
        alpha.Tick();
        beta.Tick();
        Assert.Equal(1, bus.PlaceCount);

        clock.Advance(WaymarkPeerDiscoveryService.AutoQuerySlotStepMs + WaymarkPeerDiscoveryService.MaxWindowMs);
        alpha.Tick();
        beta.Tick();
        Assert.Equal(1, bus.PlaceCount);
        Assert.NotNull(alpha.Service.LastResult);
        Assert.Empty(alpha.Service.LastResult!.Peers);
        Assert.Null(beta.Service.LastResult);
        Assert.Empty(beta.Messages);

        // 关闭状态下手动查询也应被拒绝并提示错误。
        Assert.False(beta.Service.StartQuery());
        Assert.Equal(1, bus.PlaceCount);
        Assert.NotEmpty(beta.Errors);

        // 中途重新开启后：不会补发过期的开圈自动查询，但可正常应答后续查询及手动发起查询。
        betaSettings.Enabled = true;
        beta.Tick();
        Assert.Equal(1, bus.PlaceCount);

        clock.Advance(WaymarkPeerDiscoveryService.QueryCooldownMs);
        Assert.True(alpha.Service.StartQuery());
        Assert.Equal(2, bus.PlaceCount);

        clock.Advance(50);
        beta.Tick();
        alpha.Tick();
        Assert.Equal(3, bus.PlaceCount);

        clock.Advance(WaymarkPeerDiscoveryService.MaxWindowMs);
        alpha.Tick();
        beta.Tick();
        Assert.Contains(alpha.Service.LastResult!.Peers, p => p.EntityId == 0x10000002u);

        clock.Advance(WaymarkPeerDiscoveryService.QueryCooldownMs);
        Assert.True(beta.Service.StartQuery());
        clock.Advance(50);
        alpha.Tick();
        beta.Tick();
        clock.Advance(WaymarkPeerDiscoveryService.MaxWindowMs);
        beta.Tick();
        alpha.Tick();
        Assert.Contains(beta.Service.LastResult!.Peers, p => p.EntityId == 0x10000001u);
    }

    [Fact]
    public void DisablingDiscoveryDuringAutoQueryBackoffCancelsPendingQuery()
    {
        var bus = new FakeFieldMarkerBus();
        var clock = new TestClock(10_000);
        PartyMemberSnapshot[] roster = [new(1, 0x10000001u, JobId.Bard, 100, 10_000, 10_000, 5_000, 10_000, false)];
        (ulong Id, string Name, JobId Job)[] names = [(0x10000001u, "Alpha", JobId.Bard)];

        var settings = new WaymarkPeerDiscoverySettings
        {
            Enabled = true,
            AutoQueryOnDutyStart = true,
        };
        using var alpha = CreatePeerClient(bus, clock, 0x10000001u, "Alpha", JobId.Bard, roster, names, settings, isDutyStarted: false);

        alpha.Tick();
        SetDutyStarted(alpha.World, true);
        alpha.Tick();

        clock.Advance(100);
        settings.Enabled = false;
        alpha.Tick();

        clock.Advance(1_000);
        alpha.Tick();

        Assert.Equal(0, bus.PlaceCount);
        Assert.Empty(alpha.Errors);
        Assert.Empty(alpha.Messages);
    }

    private static void SetDutyStarted(SimulatedCombatWorld world, bool started) =>
        world.SetEncounter(world.Encounter with { IsDutyStarted = started });

    private static PeerClientHarness CreatePeerClient(
        FakeFieldMarkerBus bus,
        TestClock clock,
        ulong selfObjectId,
        string selfName,
        JobId selfJob,
        PartyMemberSnapshot[] partyRoster,
        (ulong Id, string Name, JobId Job)[] entityNames,
        WaymarkPeerDiscoverySettings settings,
        bool? isDutyStarted = true)
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(1228, 1);
        world.SetLoggedIn(true);
        world.SetPlayer(SimulatedPlayer.Default with { ObjectId = selfObjectId, Name = selfName, Job = selfJob });
        world.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, InCombat = false, IsDutyStarted = isDutyStarted });
        world.SetParty(partyRoster);

        var entities = entityNames
            .Select(e => new SimEntity(
                new EntitySnapshot(e.Id, 0, CombatEntityCategory.Friendly, System.Numerics.Vector3.Zero, 0.5f, 0f, false, false, null, null, true, false, false, null, 10_000, 10_000, 10_000, 10_000, null),
                e.Name))
            .ToArray();
        world.SetEntities(entities);

        var messages = new List<string>();
        var rawMessages = new List<SeString>();
        var errors = new List<string>();
        var chatGui = CreateRecordingChatGui(messages, errors, rawMessages);
        var host = new MockDalamudHost(world);
        ServiceProvider? provider = null;
        try
        {
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            services.AddSingleton<IClock>(clock);
            services.AddSingleton<IMemApiFieldMarkers>(bus);
            services.AddSingleton(chatGui);

            provider = services.BuildServiceProvider();
            var config = provider.GetRequiredService<Configuration>();
            config.UiLanguage = "en";
            config.WaymarkPeerDiscovery = settings;
            provider.GetRequiredService<ILocalization>().Reload();

            var service = provider.GetRequiredService<WaymarkPeerDiscoveryService>();
            return new PeerClientHarness(host, provider, world, service, messages, rawMessages, errors);
        }
        catch
        {
            provider?.Dispose();
            host.Dispose();
            throw;
        }
    }

    private static IPartyList CreateNineMemberPartyList()
    {
        var members = Enumerable.Range(1, 9)
            .Select(i => DispatchProxyStub.Create<Dalamud.Game.ClientState.Party.IPartyMember>((method, _) => method.Name switch
            {
                "get_EntityId" => (uint)(0x10000000 + i),
                "get_Name" => new Dalamud.Game.Text.SeStringHandling.SeString(
                    new Dalamud.Game.Text.SeStringHandling.Payloads.TextPayload($"P{i}")),
                "get_ClassJob" => new Lumina.Excel.RowRef<Lumina.Excel.Sheets.ClassJob>(null!, (uint)JobId.Bard, null),
                _ => DispatchProxyStub.Default(method.ReturnType),
            }))
            .ToArray();

        return DispatchProxyStub.Create<IPartyList>((method, _) => method.Name switch
        {
            "get_Length" => members.Length,
            "get_Count" => members.Length,
            "GetEnumerator" => ((IEnumerable<Dalamud.Game.ClientState.Party.IPartyMember>)members).GetEnumerator(),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
    }

    private static IChatGui CreateRecordingChatGui(
        List<string> messages,
        List<string> errors,
        List<SeString>? rawMessages = null) =>
        DispatchProxyStub.Create<IChatGui>((method, args) =>
        {
            if (method.Name == "Print" && args is { Length: > 0 } && args[0] is SeString rawSe)
                rawMessages?.Add(rawSe);

            var text = args is { Length: > 0 }
                ? args[0] switch
                {
                    SeString se => se.TextValue,
                    string s => s,
                    _ => null,
                }
                : null;
            if (text is not null)
            {
                if (method.Name == "Print")
                    messages.Add(text);
                else if (method.Name == "PrintError")
                    errors.Add(text);
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    private sealed class PeerClientHarness(
        MockDalamudHost host,
        ServiceProvider provider,
        SimulatedCombatWorld world,
        WaymarkPeerDiscoveryService service,
        List<string> messages,
        List<SeString> rawMessages,
        List<string> errors) : IDisposable
    {
        public SimulatedCombatWorld World { get; } = world;
        public WaymarkPeerDiscoveryService Service { get; } = service;
        public List<string> Messages { get; } = messages;
        public List<SeString> RawMessages { get; } = rawMessages;
        public List<string> Errors { get; } = errors;

        public void Tick() => Service.OnFrameworkUpdate();

        public string TranslateZh(string key, params object?[] args)
        {
            var config = provider.GetRequiredService<Configuration>();
            var loc = provider.GetRequiredService<ILocalization>();
            var previous = config.UiLanguage;
            config.UiLanguage = "zh-CN";
            loc.Reload();
            try
            {
                return loc.Translate(key, args);
            }
            finally
            {
                config.UiLanguage = previous;
                loc.Reload();
            }
        }

        public void Dispose()
        {
            provider.Dispose();
            host.Dispose();
        }
    }

    private sealed class FakeFieldMarkerBus : IMemApiFieldMarkers
    {
        private readonly FieldMarkerState[] _markers = new FieldMarkerState[IMemApiFieldMarkers.SlotCount];

        public int PlaceCount { get; private set; }
        public int PresetCount { get; private set; }

        public void Seed(ReadOnlySpan<FieldMarkerState> markers) =>
            markers[..IMemApiFieldMarkers.SlotCount].CopyTo(_markers);

        public FieldMarkerState[] Snapshot() => _markers.ToArray();

        public bool TryReadAll(Span<FieldMarkerState> destination)
        {
            if (destination.Length < IMemApiFieldMarkers.SlotCount)
                return false;
            _markers.CopyTo(destination);
            return true;
        }

        public bool Place(int slotIndex, int xMm, int yMm, int zMm)
        {
            if ((uint)slotIndex >= IMemApiFieldMarkers.SlotCount)
                return false;
            _markers[slotIndex] = new FieldMarkerState(true, xMm, yMm, zMm);
            PlaceCount++;
            return true;
        }

        public bool Clear(int slotIndex)
        {
            if ((uint)slotIndex >= IMemApiFieldMarkers.SlotCount)
                return false;
            _markers[slotIndex] = default;
            return true;
        }

        public bool PlacePreset(ReadOnlySpan<FieldMarkerState> markers)
        {
            if (markers.Length < IMemApiFieldMarkers.SlotCount)
                return false;
            markers[..IMemApiFieldMarkers.SlotCount].CopyTo(_markers);
            PresetCount++;
            return true;
        }
    }

    private sealed class TestClock(long initialMs) : IClock
    {
        private long _elapsedMs = initialMs;
        public long ElapsedMs => _elapsedMs;
        public long ElapsedMicroseconds => _elapsedMs * 1000L;
        public void Advance(long ms) => _elapsedMs += ms;
    }
}
