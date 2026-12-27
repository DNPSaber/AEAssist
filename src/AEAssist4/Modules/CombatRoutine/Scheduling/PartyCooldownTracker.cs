using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 队伍 2 分钟团辅与打断冷却追踪器（单线程、零堆分配固定槽位）：
/// 观测小队成员施放的 11 类 120s 团辅技能与 <c>Interject</c>/<c>HeadGraze</c>（30s CD），
/// 在团灭 <c>DirectorUpdate</c>（<c>0x40000001</c>/<c>0x40000005</c>）或显式复位时清空。
/// </summary>
public sealed class PartyCooldownTracker
{
    /// <summary>团辅技能默认冷却时长（毫秒）。</summary>
    public const long RaidBuffCooldownMs = 120_000L;

    /// <summary>打断技能（插言/伤头）冷却时长（毫秒）。</summary>
    public const long InterruptCooldownMs = 30_000L;

    /// <summary>插言（Interject）技能 ID。</summary>
    public const uint InterjectActionId = 7538u;

    /// <summary>伤头（Head Graze）技能 ID。</summary>
    public const uint HeadGrazeActionId = 7551u;

    private const uint DirectorUpdateWipeReset = 0x40000001u;
    private const uint DirectorUpdateWipeFadeOut = 0x40000005u;
    private const int MaxPartySlots = 8;
    private const int MaxTrackedEntries = 32;

    private struct CooldownEntry
    {
        public ulong CasterObjectId;
        public uint CanonicalActionId;
        public int PartySlot;
        public long ReadyAtMs;
        public bool IsRaidBuff;
        public bool IsInterrupt;
    }

    private readonly CooldownEntry[] _entries = new CooldownEntry[MaxTrackedEntries];
    private int _entryCount;
    private long _lastObservedMs;

    /// <summary>当前已知追踪条目数。</summary>
    public int TrackedCount => _entryCount;

    /// <summary>
    /// 距离下一次任意已观测小队 2 分钟团辅就绪的剩余毫秒数；尚无任何观测记录时返回 null。
    /// </summary>
    public long? GetNextPartyRaidBuffInMs(long nowMs)
    {
        long? earliest = null;
        for (var i = 0; i < _entryCount; i++)
        {
            if (!_entries[i].IsRaidBuff)
                continue;
            var rem = Math.Max(0L, _entries[i].ReadyAtMs - nowMs);
            if (!earliest.HasValue || rem < earliest.Value)
                earliest = rem;
        }
        return earliest;
    }

    /// <summary>距离下一次任意已观测小队 2 分钟团辅就绪的剩余毫秒数（基于最近观测时间）。</summary>
    public long? NextPartyRaidBuffInMs => GetNextPartyRaidBuffInMs(_lastObservedMs);

    /// <summary>判断小队中是否仍有至少一名已知打断职业的打断技能已就绪；无观测记录时返回 true。</summary>
    public bool IsAnyPartyInterruptReady(long nowMs, int knownInterruptMemberCount = 0)
    {
        var onCooldown = 0;
        var seenInterruptCasters = 0;
        for (var i = 0; i < _entryCount; i++)
        {
            if (!_entries[i].IsInterrupt)
                continue;
            seenInterruptCasters++;
            if (_entries[i].ReadyAtMs > nowMs)
                onCooldown++;
            else
                return true;
        }

        if (knownInterruptMemberCount > 0)
            return onCooldown < knownInterruptMemberCount;

        return seenInterruptCasters == 0 || onCooldown < seenInterruptCasters;
    }

    /// <summary>基于最近观测时间判断小队中是否仍有可用打断技能。</summary>
    public bool AnyPartyInterruptReady => IsAnyPartyInterruptReady(_lastObservedMs);

    /// <summary>清空全部追踪冷却记录。</summary>
    public void Reset()
    {
        Array.Clear(_entries);
        _entryCount = 0;
        _lastObservedMs = 0L;
    }

    /// <summary>观测 <c>DirectorUpdate</c> 参数；命中团灭重置事件（<c>0x40000001</c>/<c>0x40000005</c>）时清零冷却。</summary>
    public bool ObserveDirectorUpdate(uint param1, uint param2 = 0u)
    {
        if (param1 is DirectorUpdateWipeReset or DirectorUpdateWipeFadeOut
            || param2 is DirectorUpdateWipeReset or DirectorUpdateWipeFadeOut)
        {
            Reset();
            return true;
        }
        return false;
    }

    /// <summary>观测单条战斗事件，记录小队成员施放的 2 分钟团辅与打断技能冷却。</summary>
    public void ObserveEvent(
        in CombatEvent evt,
        ulong localPlayerObjectId,
        ReadOnlySpan<PartyMemberSnapshot> party,
        long nowMs)
    {
        if (nowMs > _lastObservedMs)
            _lastObservedMs = nowMs;

        if (evt.Kind != CombatEventKind.ActionEffect || evt.ActionId == 0u || evt.ActorObjectId == 0UL)
            return;

        if (!TryClassifyAction(evt.ActionId, out var canonicalId, out var cooldownMs, out var isRaidBuff, out var isInterrupt))
            return;

        var slot = ResolvePartySlot(evt.ActorObjectId, localPlayerObjectId, party);
        if (slot < 0)
            return;

        var readyAtMs = nowMs + cooldownMs;
        for (var i = 0; i < _entryCount; i++)
        {
            if (_entries[i].CasterObjectId == evt.ActorObjectId && _entries[i].CanonicalActionId == canonicalId)
            {
                _entries[i].PartySlot = slot;
                _entries[i].ReadyAtMs = readyAtMs;
                return;
            }
        }

        if (_entryCount < MaxTrackedEntries)
        {
            _entries[_entryCount++] = new CooldownEntry
            {
                CasterObjectId = evt.ActorObjectId,
                CanonicalActionId = canonicalId,
                PartySlot = slot,
                ReadyAtMs = readyAtMs,
                IsRaidBuff = isRaidBuff,
                IsInterrupt = isInterrupt
            };
        }
    }

    /// <summary>查询指定施法者实体某技能的剩余冷却时间（毫秒；未记录或已就绪返回 0）。</summary>
    public long GetCooldownRemainingMs(ulong casterObjectId, uint actionId, long nowMs)
    {
        if (!TryNormalizeActionId(actionId, out var canonicalId))
            return 0L;

        for (var i = 0; i < _entryCount; i++)
        {
            if (_entries[i].CasterObjectId == casterObjectId && _entries[i].CanonicalActionId == canonicalId)
                return Math.Max(0L, _entries[i].ReadyAtMs - nowMs);
        }
        return 0L;
    }

    /// <summary>按小队槽位（0..7）查询某技能的剩余冷却时间（毫秒；未记录或已就绪返回 0）。</summary>
    public long GetSlotCooldownRemainingMs(int slotIndex, uint actionId, long nowMs)
    {
        if ((uint)slotIndex >= MaxPartySlots || !TryNormalizeActionId(actionId, out var canonicalId))
            return 0L;

        for (var i = 0; i < _entryCount; i++)
        {
            if (_entries[i].PartySlot == slotIndex && _entries[i].CanonicalActionId == canonicalId)
                return Math.Max(0L, _entries[i].ReadyAtMs - nowMs);
        }
        return 0L;
    }

    /// <summary>将团辅变体 ID 归并至规范 ID（如舞步不同完成度、夺取/毒盛）。</summary>
    public static bool TryNormalizeActionId(uint actionId, out uint canonicalActionId)
        => TryClassifyAction(actionId, out canonicalActionId, out _, out _, out _);

    private static bool TryClassifyAction(
        uint actionId,
        out uint canonicalActionId,
        out long cooldownMs,
        out bool isRaidBuff,
        out bool isInterrupt)
    {
        isRaidBuff = false;
        isInterrupt = false;
        switch (actionId)
        {
            // 11 类 2 分钟团辅（120s CD，ID 已核对自 AEAssist4.Jobs）。
            case 3557u: // Battle Litany
            case 7396u: // Brotherhood
            case 7520u: // Embolden
            case 16552u: // Divination
            case 7436u: // Chain Stratagem
            case 24405u: // Arcane Circle
            case 25801u: // Searing Light
            case 118u: // Battle Voice
            case 25785u: // Radiant Finale
            case 34675u: // Starry Muse
                canonicalActionId = actionId;
                cooldownMs = RaidBuffCooldownMs;
                isRaidBuff = true;
                return true;
            case 16004u: // Technical Finish
            case 16193u: // Single Technical Finish
            case 16194u: // Double Technical Finish
            case 16195u: // Triple Technical Finish
            case 16196u: // Quadruple Technical Finish
                canonicalActionId = 16004u;
                cooldownMs = RaidBuffCooldownMs;
                isRaidBuff = true;
                return true;
            case 2248u: // Mug
            case 36957u: // Dokumori
                canonicalActionId = 2248u;
                cooldownMs = RaidBuffCooldownMs;
                isRaidBuff = true;
                return true;
            case InterjectActionId:
            case HeadGrazeActionId:
                canonicalActionId = actionId;
                cooldownMs = InterruptCooldownMs;
                isInterrupt = true;
                return true;
            default:
                canonicalActionId = 0u;
                cooldownMs = 0L;
                return false;
        }
    }

    private static int ResolvePartySlot(ulong actorObjectId, ulong localPlayerObjectId, ReadOnlySpan<PartyMemberSnapshot> party)
    {
        for (var i = 0; i < party.Length && i < MaxPartySlots; i++)
        {
            if (party[i].ObjectId == actorObjectId)
                return i;
        }

        return localPlayerObjectId != 0UL && actorObjectId == localPlayerObjectId ? 0 : -1;
    }
}
