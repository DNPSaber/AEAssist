using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.Services;

/// <summary>
/// 基于公开场地标点毫米校验码的零外服队友发现服务。
/// 支持面板手动查询与进本开圈自动错峰查询，默认自动应答并自动还原场地标点；
/// 本地聊天框仅在自己发起或触发自动查询时输出结果。
/// </summary>
[Service]
internal sealed class WaymarkPeerDiscoveryService : IFrameworkUpdate
{
    internal const long QueryCooldownMs = 3000;
    internal const long RespondCooldownMs = 5000;
    internal const long SelfEchoSuppressMs = 2500;
    internal const long InitialWindowMs = 800;
    internal const long ExtendWindowMs = 350;
    internal const long MaxWindowMs = 2000;
    internal const long AutoQueryBaseDelayMs = 300;
    internal const long AutoQuerySlotStepMs = 300;

    private readonly IMemApiFieldMarkers _fieldMarkers;
    private readonly IMemApiClient _client;
    private readonly IMemApiAura _aura;
    private readonly IMemApiDuty _duty;
    private readonly IPartyList _partyList;
    private readonly IObjectTable _objectTable;
    private readonly IChatGui _chatGui;
    private readonly ILocalization _localization;
    private readonly IClock _clock;
    private readonly Configuration _configuration;

    private readonly FieldMarkerState[] _previous = new FieldMarkerState[IMemApiFieldMarkers.SlotCount];
    private readonly FieldMarkerState[] _preQuerySnapshot = new FieldMarkerState[IMemApiFieldMarkers.SlotCount];
    private readonly List<WaymarkPeerEntry> _sessionPeers = [];

    private bool _hasBaseline;
    private uint _lastTerritoryId;

    private bool? _lastDutyStarted;
    private bool _autoQueriedForCurrentDuty;
    private bool _autoQueryPending;
    private long _autoQueryFireAtMs;

    private bool _sessionActive;
    private bool _sessionIsInitiator;
    private bool _sessionShouldPrint;
    private bool _sessionIsAutoQuery;
    private long _sessionStartedAtMs;
    private long _sessionDeadlineMs;

    private int _lastSentSlot = -1;
    private WaymarkPeerPacket _lastSentPacket;
    private long _lastSentAtMs = long.MinValue;
    private long _lastQueryAtMs = long.MinValue;
    private long _lastRespondAtMs = long.MinValue;
    private byte _nonceCounter;

    private readonly record struct PartyRosterMember(uint EntityId, string Name, uint JobRowId, string? JobName);

    public WaymarkPeerDiscoveryService(
        IMemApiFieldMarkers fieldMarkers,
        IMemApiClient client,
        IMemApiAura aura,
        IMemApiDuty duty,
        IPartyList partyList,
        IObjectTable objectTable,
        IChatGui chatGui,
        ILocalization localization,
        IClock clock,
        Configuration configuration)
    {
        _fieldMarkers = fieldMarkers;
        _client = client;
        _aura = aura;
        _duty = duty;
        _partyList = partyList;
        _objectTable = objectTable;
        _chatGui = chatGui;
        _localization = localization;
        _clock = clock;
        _configuration = configuration;
    }

    int IFrameworkUpdate.Priority => UpdatePriorities.WaymarkPeerDiscovery;

    /// <summary>当前副本最近一次以自身视角完成查询的结果；切图时重置。</summary>
    public WaymarkPeerQueryResult? LastResult { get; private set; }

    /// <summary>当前是否处于收集应答的活跃窗口中。</summary>
    public bool IsQueryActive => _sessionActive;

    /// <summary>从设置面板手动发起一次实名标点侧信道查询。</summary>
    public bool StartQuery()
    {
        _autoQueryPending = false;
        if (!GetSettings().Enabled)
        {
            HostChatFormatter.PrintError(_chatGui, _localization.Translate("waymark_peers.err_disabled")); // 已关闭同队 AE 用户查询与应答
            return false;
        }

        if (_duty.IsBoundByDuty())
            _autoQueriedForCurrentDuty = true;

        return TryStartQueryCore(isManual: true);
    }

    public void OnFrameworkUpdate()
    {
        var territoryId = _duty.GetCurrentTerritoryId();
        if (territoryId != _lastTerritoryId)
        {
            _lastTerritoryId = territoryId;
            _hasBaseline = false;
            CancelSession();
            LastResult = null;
            _lastDutyStarted = null;
            _autoQueriedForCurrentDuty = false;
            _autoQueryPending = false;
        }

        if (!GetSettings().Enabled)
        {
            _hasBaseline = false;
            _autoQueryPending = false;
            if (_sessionActive)
                CancelSession();
            return;
        }

        Span<FieldMarkerState> current = stackalloc FieldMarkerState[IMemApiFieldMarkers.SlotCount];
        if (!_fieldMarkers.TryReadAll(current))
        {
            _hasBaseline = false;
            return;
        }

        if (!_hasBaseline)
        {
            current.CopyTo(_previous);
            _hasBaseline = true;
            _lastDutyStarted = _duty.IsDutyStarted();
            return;
        }

        var nowMs = _clock.ElapsedMs;
        for (var slot = 0; slot < IMemApiFieldMarkers.SlotCount; slot++)
        {
            if (current[slot] == _previous[slot])
                continue;

            _previous[slot] = current[slot];
            if (current[slot].Active && WaymarkPeerCodec.TryDecode(slot, current[slot], out var packet))
                HandleIncomingPacket(packet, current, nowMs);
        }

        if (_sessionActive && nowMs >= _sessionDeadlineMs)
            CompleteSession(nowMs);

        ProcessDutyStartAutoQuery(nowMs);
    }

    private bool TryStartQueryCore(bool isManual)
    {
        if (!GetSettings().Enabled)
        {
            if (isManual)
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("waymark_peers.err_disabled")); // 已关闭同队 AE 用户查询与应答
            return false;
        }

        if (!TryValidateEnvironment(out var errorKey))
        {
            if (isManual)
                HostChatFormatter.PrintError(_chatGui, _localization.Translate(errorKey)); // 环境或状态不满足查询条件
            return false;
        }

        var nowMs = _clock.ElapsedMs;
        if (_lastQueryAtMs != long.MinValue && nowMs - _lastQueryAtMs < QueryCooldownMs)
        {
            if (isManual)
            {
                var waitSec = Math.Max(1, (int)Math.Ceiling((QueryCooldownMs - (nowMs - _lastQueryAtMs)) / 1000.0));
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("waymark_peers.err_cooldown", waitSec)); // 标点查询冷却中
            }

            return false;
        }

        Span<FieldMarkerState> snapshot = stackalloc FieldMarkerState[IMemApiFieldMarkers.SlotCount];
        if (!_fieldMarkers.TryReadAll(snapshot))
        {
            if (isManual)
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("waymark_peers.err_unavailable")); // 场地标点控制器当前不可用
            return false;
        }

        var roster = CollectPartyRoster();
        Span<uint> partyIds = stackalloc uint[roster.Count];
        for (var i = 0; i < roster.Count; i++)
            partyIds[i] = roster[i].EntityId;

        Span<uint> shiftedSlots = stackalloc uint[IMemApiFieldMarkers.SlotCount];
        var partyCount = WaymarkPeerCodec.BuildShiftedPartySlots(partyIds, shiftedSlots);
        if (partyCount <= 0)
        {
            if (isManual)
            {
                HostChatFormatter.PrintError(_chatGui, _localization.Translate(
                    partyCount < 0 ? "waymark_peers.err_party_too_large" : "waymark_peers.err_unavailable")); // 小队人数超限或不可用
            }

            return false;
        }

        var localId = GetLocalEntityId();
        var localSlot = WaymarkPeerCodec.FindSlotForEntity(shiftedSlots, localId);
        if (localSlot < 0)
        {
            if (isManual)
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("waymark_peers.err_unavailable")); // 无法定位自身小队槽位
            return false;
        }

        const WaymarkPeerFlags flags = WaymarkPeerFlags.IsInitiator | WaymarkPeerFlags.SupportsRestore;
        var nonce = NextNonce(localId);
        var encoded = WaymarkPeerCodec.Encode(localSlot, snapshot[localSlot], flags, nonce);

        snapshot.CopyTo(_preQuerySnapshot);
        snapshot.CopyTo(_previous);
        _hasBaseline = true;
        _lastTerritoryId = _duty.GetCurrentTerritoryId();

        if (!_fieldMarkers.Place(localSlot, encoded.XMm, encoded.YMm, encoded.ZMm))
        {
            if (isManual)
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("waymark_peers.err_place_failed")); // 放置公开场地标点失败
            return false;
        }

        _lastSentSlot = localSlot;
        _lastSentPacket = new WaymarkPeerPacket(localSlot, flags, nonce);
        _lastSentAtMs = nowMs;
        _lastQueryAtMs = nowMs;

        BeginSession(nowMs, isInitiator: true, shouldPrint: true, isAutoQuery: !isManual);

        if (isManual)
            HostChatFormatter.Print(_chatGui, _localization.Translate("waymark_peers.started")); // 已发起标点同款查询

        return true;
    }

    private void ProcessDutyStartAutoQuery(long nowMs)
    {
        var dutyStarted = _duty.IsDutyStarted();
        var settings = GetSettings();

        if (_lastDutyStarted == false
            && dutyStarted == true
            && !_autoQueriedForCurrentDuty
            && settings.Enabled
            && settings.AutoQueryOnDutyStart
            && _client.IsLoggedIn
            && !_aura.IsBetweenAreas()
            && !_aura.IsInCombat()
            && _duty.IsBoundByDuty()
            && !_duty.IsPvP())
        {
            var roster = CollectPartyRoster();
            Span<uint> partyIds = stackalloc uint[roster.Count];
            for (var i = 0; i < roster.Count; i++)
                partyIds[i] = roster[i].EntityId;

            var rank = WaymarkPeerCodec.GetSortedPartyRank(partyIds, GetLocalEntityId());
            if (rank >= 0)
            {
                _autoQueryPending = true;
                _autoQueryFireAtMs = nowMs + AutoQueryBaseDelayMs + rank * AutoQuerySlotStepMs;
            }
        }

        _lastDutyStarted = dutyStarted;

        if (!_autoQueryPending)
            return;

        if (!settings.Enabled
            || !settings.AutoQueryOnDutyStart
            || !_client.IsLoggedIn
            || _aura.IsBetweenAreas()
            || _aura.IsInCombat()
            || !_duty.IsBoundByDuty()
            || _duty.IsPvP())
        {
            // 开圈前已被关闭或已抢先开怪/切出，静默取消自动查询。
            _autoQueryPending = false;
            _autoQueriedForCurrentDuty = true;
            return;
        }

        if (nowMs >= _autoQueryFireAtMs)
        {
            _autoQueryPending = false;
            _autoQueriedForCurrentDuty = true;
            TryStartQueryCore(isManual: false);
        }
    }

    private void HandleIncomingPacket(WaymarkPeerPacket packet, ReadOnlySpan<FieldMarkerState> currentMarkers, long nowMs)
    {
        if (!GetSettings().Enabled)
            return;

        var isSelfEcho = _lastSentAtMs != long.MinValue
            && packet.SlotIndex == _lastSentSlot
            && packet == _lastSentPacket
            && nowMs - _lastSentAtMs <= SelfEchoSuppressMs;

        // 发起者收到自己问询包的服务器回显时忽略，避免重复应答自身。
        if (packet.Flags.HasFlag(WaymarkPeerFlags.IsInitiator))
        {
            if (isSelfEcho)
                return;

            var roster = CollectPartyRoster();
            Span<uint> shiftedSlots = stackalloc uint[IMemApiFieldMarkers.SlotCount];
            if (!TryBuildShiftedSlots(roster, shiftedSlots))
                return;

            TryAutoRespond(currentMarkers, shiftedSlots, nowMs);

            // 若自身也正排队等待开圈自动查询，直接搭便车取消重复发包，但仍保留自己的本地结果打印。
            if (_autoQueryPending && GetSettings().AutoQueryOnDutyStart)
            {
                _autoQueryPending = false;
                _autoQueriedForCurrentDuty = true;
                BeginSession(nowMs, isInitiator: false, shouldPrint: true, isAutoQuery: true);
                AddResolvedPeer(ResolveEntry(packet, roster, shiftedSlots));
            }

            return;
        }

        if (!_sessionActive)
            return;

        var answerRoster = CollectPartyRoster();
        Span<uint> answerShiftedSlots = stackalloc uint[IMemApiFieldMarkers.SlotCount];
        if (!TryBuildShiftedSlots(answerRoster, answerShiftedSlots))
            return;

        AddResolvedPeer(ResolveEntry(packet, answerRoster, answerShiftedSlots));
        _sessionDeadlineMs = Math.Min(_sessionStartedAtMs + MaxWindowMs, nowMs + ExtendWindowMs);
    }

    private void TryAutoRespond(
        ReadOnlySpan<FieldMarkerState> currentMarkers,
        ReadOnlySpan<uint> shiftedSlots,
        long nowMs)
    {
        if (!GetSettings().Enabled)
            return;

        if (_lastRespondAtMs != long.MinValue && nowMs - _lastRespondAtMs < RespondCooldownMs)
            return;

        if (!TryValidateEnvironment(out _))
            return;

        var localId = GetLocalEntityId();
        var localSlot = WaymarkPeerCodec.FindSlotForEntity(shiftedSlots, localId);
        if (localSlot < 0)
            return;

        const WaymarkPeerFlags flags = WaymarkPeerFlags.SupportsRestore;
        var nonce = NextNonce(localId);
        var encoded = WaymarkPeerCodec.Encode(localSlot, currentMarkers[localSlot], flags, nonce);

        if (!_fieldMarkers.Place(localSlot, encoded.XMm, encoded.YMm, encoded.ZMm))
        {
            CoreLogger.Warning("Waymark peer discovery auto-response failed to place field marker.");
            return;
        }

        _lastSentSlot = localSlot;
        _lastSentPacket = new WaymarkPeerPacket(localSlot, flags, nonce);
        _lastSentAtMs = nowMs;
        _lastRespondAtMs = nowMs;
    }

    private void BeginSession(long nowMs, bool isInitiator, bool shouldPrint, bool isAutoQuery)
    {
        _sessionActive = true;
        _sessionIsInitiator = isInitiator;
        _sessionShouldPrint = shouldPrint;
        _sessionIsAutoQuery = isAutoQuery;
        _sessionStartedAtMs = nowMs;
        _sessionDeadlineMs = nowMs + InitialWindowMs;
        _sessionPeers.Clear();
    }

    private void CancelSession()
    {
        _sessionActive = false;
        _sessionIsInitiator = false;
        _sessionShouldPrint = false;
        _sessionIsAutoQuery = false;
        _sessionPeers.Clear();
    }

    private void CompleteSession(long nowMs)
    {
        var wasInitiator = _sessionIsInitiator;
        var shouldPrint = _sessionShouldPrint;
        var isAutoQuery = _sessionIsAutoQuery;
        var peers = _sessionPeers.ToArray();
        CancelSession();

        if (shouldPrint)
        {
            var result = new WaymarkPeerQueryResult(nowMs, peers);
            LastResult = result;
            // 自动查询且队伍内无其他 AE 用户时静默，不向本地聊天框刷提示。
            if (!isAutoQuery || peers.Length > 0)
                PrintResultToChat(result);
        }

        if (wasInitiator
            && _client.IsLoggedIn
            && !_aura.IsInCombat()
            && _duty.IsBoundByDuty())
        {
            if (_fieldMarkers.PlacePreset(_preQuerySnapshot))
                Array.Copy(_preQuerySnapshot, _previous, IMemApiFieldMarkers.SlotCount);
        }
    }

    private void AddResolvedPeer(WaymarkPeerEntry entry)
    {
        var localId = GetLocalEntityId();
        if (entry.EntityId == 0 || entry.EntityId == localId)
            return;

        for (var i = 0; i < _sessionPeers.Count; i++)
        {
            if (_sessionPeers[i].EntityId == entry.EntityId)
            {
                _sessionPeers[i] = entry;
                return;
            }
        }

        _sessionPeers.Add(entry);
    }

    /// <summary>格式化当前副本查询结果汇总（含每位检测到的同队 AE 用户的职业与角色名；多名时换行逐行展示）。</summary>
    public string FormatResultSummary(WaymarkPeerQueryResult result)
    {
        if (result.Peers.Count == 0)
            return _localization.Translate("waymark_peers.result_summary", 0);

        if (result.Peers.Count == 1)
            return _localization.Translate("waymark_peers.result_summary_with_peers", 1, result.Peers[0].DisplayName);

        var peerLines = string.Join('\n', result.Peers.Select(static peer => $"- {peer.DisplayName}"));
        return _localization.Translate("waymark_peers.result_summary_multiline", result.Peers.Count, peerLines);
    }

    /// <summary>构造带原生职业图标的聊天栏富文本正文。</summary>
    internal SeString FormatResultChatBody(WaymarkPeerQueryResult result)
    {
        var builder = new SeStringBuilder();
        if (result.Peers.Count == 0)
        {
            builder.AddText(_localization.Translate("waymark_peers.result_summary", 0));
            return builder.Build();
        }

        if (result.Peers.Count == 1)
        {
            builder.AddText(_localization.Translate("waymark_peers.result_summary_inline_prefix", 1));
            AppendPeerRich(builder, result.Peers[0]);
            return builder.Build();
        }

        builder.AddText(_localization.Translate("waymark_peers.result_summary_header", result.Peers.Count));
        for (var i = 0; i < result.Peers.Count; i++)
        {
            builder.AddText("\n- ");
            AppendPeerRich(builder, result.Peers[i]);
        }

        return builder.Build();
    }

    /// <summary>将职业行号映射为聊天栏可用的 <see cref="BitmapFontIcon"/> 职业图标。</summary>
    internal static bool TryGetJobBitmapFontIcon(uint jobRowId, out BitmapFontIcon icon)
    {
        icon = (JobId)jobRowId switch
        {
            JobId.Gladiator => BitmapFontIcon.Gladiator,
            JobId.Pugilist => BitmapFontIcon.Pugilist,
            JobId.Marauder => BitmapFontIcon.Marauder,
            JobId.Lancer => BitmapFontIcon.Lancer,
            JobId.Archer => BitmapFontIcon.Archer,
            JobId.Conjurer => BitmapFontIcon.Conjurer,
            JobId.Thaumaturge => BitmapFontIcon.Thaumaturge,
            JobId.Carpenter => BitmapFontIcon.Carpenter,
            JobId.Blacksmith => BitmapFontIcon.Blacksmith,
            JobId.Armorer => BitmapFontIcon.Armorer,
            JobId.Goldsmith => BitmapFontIcon.Goldsmith,
            JobId.Leatherworker => BitmapFontIcon.Leatherworker,
            JobId.Weaver => BitmapFontIcon.Weaver,
            JobId.Alchemist => BitmapFontIcon.Alchemist,
            JobId.Culinarian => BitmapFontIcon.Culinarian,
            JobId.Miner => BitmapFontIcon.Miner,
            JobId.Botanist => BitmapFontIcon.Botanist,
            JobId.Fisher => BitmapFontIcon.Fisher,
            JobId.Paladin => BitmapFontIcon.Paladin,
            JobId.Monk => BitmapFontIcon.Monk,
            JobId.Warrior => BitmapFontIcon.Warrior,
            JobId.Dragoon => BitmapFontIcon.Dragoon,
            JobId.Bard => BitmapFontIcon.Bard,
            JobId.WhiteMage => BitmapFontIcon.WhiteMage,
            JobId.BlackMage => BitmapFontIcon.BlackMage,
            JobId.Arcanist => BitmapFontIcon.Arcanist,
            JobId.Summoner => BitmapFontIcon.Summoner,
            JobId.Scholar => BitmapFontIcon.Scholar,
            JobId.Rogue => BitmapFontIcon.Rogue,
            JobId.Ninja => BitmapFontIcon.Ninja,
            JobId.Machinist => BitmapFontIcon.Machinist,
            JobId.DarkKnight => BitmapFontIcon.DarkKnight,
            JobId.Astrologian => BitmapFontIcon.Astrologian,
            JobId.Samurai => BitmapFontIcon.Samurai,
            JobId.RedMage => BitmapFontIcon.RedMage,
            JobId.BlueMage => BitmapFontIcon.BlueMage,
            JobId.Gunbreaker => BitmapFontIcon.Gunbreaker,
            JobId.Dancer => BitmapFontIcon.Dancer,
            JobId.Reaper => BitmapFontIcon.Reaper,
            JobId.Sage => BitmapFontIcon.Sage,
            JobId.Viper => BitmapFontIcon.Viper,
            JobId.Pictomancer => BitmapFontIcon.Pictomancer,
            JobId.Beastmaster => BitmapFontIcon.Beastmaster,
            _ => BitmapFontIcon.None,
        };
        return icon != BitmapFontIcon.None;
    }

    private static void AppendPeerRich(SeStringBuilder builder, WaymarkPeerEntry peer)
    {
        if (TryGetJobBitmapFontIcon(peer.JobRowId, out var icon) && !string.IsNullOrWhiteSpace(peer.Name))
        {
            builder.AddIcon(icon).AddText(" ").AddText(peer.Name);
            return;
        }

        builder.AddText(peer.DisplayName);
    }

    private void PrintResultToChat(WaymarkPeerQueryResult result)
    {
        HostChatFormatter.Print(_chatGui, FormatResultChatBody(result)); // 队伍中共有{0}名AE用户与你一同战斗
    }

    private bool TryValidateEnvironment(out string errorKey)
    {
        if (!_client.IsLoggedIn)
        {
            errorKey = "waymark_peers.err_not_logged_in";
            return false;
        }

        if (_aura.IsBetweenAreas())
        {
            errorKey = "waymark_peers.err_between_areas";
            return false;
        }

        if (!_duty.IsBoundByDuty())
        {
            errorKey = "waymark_peers.err_not_in_duty";
            return false;
        }

        if (_duty.IsPvP())
        {
            errorKey = "waymark_peers.err_pvp";
            return false;
        }

        if (_aura.IsInCombat())
        {
            errorKey = "waymark_peers.err_in_combat";
            return false;
        }

        errorKey = string.Empty;
        return true;
    }

    private List<PartyRosterMember> CollectPartyRoster()
    {
        var members = new List<PartyRosterMember>(IMemApiFieldMarkers.SlotCount);
        foreach (var member in _partyList)
        {
            if (member is not { EntityId: > 0 and not 0xE0000000 and var id })
                continue;
            AddMemberIfMissing(
                members,
                id,
                member.Name.TextValue,
                member.ClassJob.RowId,
                member.ClassJob.ValueNullable?.Name.ToString());
        }

        var localId = GetLocalEntityId();
        if (localId is > 0 and not 0xE0000000)
        {
            var local = _objectTable.LocalPlayer;
            var localName = _client.LocalPlayer?.Name ?? local?.Name.TextValue ?? string.Empty;
            var localJob = local?.ClassJob.RowId ?? (uint?)_client.LocalPlayer?.ClassJobId ?? 0u;
            var localJobName = local?.ClassJob.ValueNullable?.Name.ToString();
            AddMemberIfMissing(members, localId, localName, localJob, localJobName);
        }

        return members;
    }

    private static void AddMemberIfMissing(
        List<PartyRosterMember> members,
        uint entityId,
        string name,
        uint jobRowId,
        string? jobName)
    {
        for (var i = 0; i < members.Count; i++)
        {
            if (members[i].EntityId == entityId)
                return;
        }

        members.Add(new PartyRosterMember(entityId, name, jobRowId, jobName));
    }

    private static bool TryBuildShiftedSlots(List<PartyRosterMember> roster, Span<uint> shiftedSlots)
    {
        Span<uint> partyIds = stackalloc uint[roster.Count];
        for (var i = 0; i < roster.Count; i++)
            partyIds[i] = roster[i].EntityId;
        return WaymarkPeerCodec.BuildShiftedPartySlots(partyIds, shiftedSlots) > 0;
    }

    private WaymarkPeerEntry ResolveEntry(WaymarkPeerPacket packet, List<PartyRosterMember> roster, ReadOnlySpan<uint> shiftedSlots)
    {
        var entityId = (uint)packet.SlotIndex < IMemApiFieldMarkers.SlotCount ? shiftedSlots[packet.SlotIndex] : 0u;
        var member = FindMember(roster, entityId);
        var displayName = FormatMemberName(member);
        return new WaymarkPeerEntry(entityId, displayName, member?.JobRowId ?? 0u, member?.Name ?? string.Empty);
    }

    private string FormatMemberName(PartyRosterMember? member)
    {
        if (member is null || string.IsNullOrWhiteSpace(member.Value.Name))
            return _localization.Translate("waymark_peers.unknown_player"); // 未知队友

        var m = member.Value;
        if (!string.IsNullOrWhiteSpace(m.JobName))
            return $"[{m.JobName}] {m.Name}";

        var job = (JobId)m.JobRowId;
        if (m.JobRowId != 0 && Enum.IsDefined(job))
            return $"[{job}] {m.Name}";

        return m.Name;
    }

    private static PartyRosterMember? FindMember(List<PartyRosterMember> roster, uint entityId)
    {
        if (entityId == 0)
            return null;

        for (var i = 0; i < roster.Count; i++)
        {
            if (roster[i].EntityId == entityId)
                return roster[i];
        }

        return null;
    }

    private uint GetLocalEntityId() =>
        _client.LocalPlayer?.EntityId
        ?? _objectTable.LocalPlayer?.EntityId
        ?? 0u;

    private byte NextNonce(uint localEntityId)
    {
        _nonceCounter = (byte)((_nonceCounter + 1) & 0x07);
        var mixed = (localEntityId ^ (localEntityId >> 3) ^ (localEntityId >> 6) ^ _nonceCounter) & 0x07;
        return (byte)mixed;
    }

    private WaymarkPeerDiscoverySettings GetSettings() =>
        _configuration.WaymarkPeerDiscovery ?? new WaymarkPeerDiscoverySettings();
}
