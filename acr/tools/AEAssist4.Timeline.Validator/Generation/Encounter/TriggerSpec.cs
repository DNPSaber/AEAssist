using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

/// <summary>
/// 离线阶段规格 DSL 的强类型触发器工厂：完整覆盖 schema v4 的 18 类原子/组合触发器，
/// 并提供 <see cref="Retire"/>、<see cref="RetireByName"/>、<see cref="GuardedRetire"/> 与
/// <see cref="PacketWithFallback"/> 等语义辅助器以消除手写 JSON 错漏。
/// </summary>
public static class TriggerSpec
{
    private static readonly HashSet<string> PacketOnlyKinds = new(StringComparer.Ordinal)
    {
        "headmarker",
        "tether",
        "map-effect",
        "director-update",
        "action-timeline",
    };

    /// <summary>构造阶段相对时间触发器（<c>time</c>）。</summary>
    public static EncounterTriggerSpec Time(long atMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(atMs);
        return new EncounterTriggerSpec("time", AtMs: atMs);
    }

    /// <summary>构造实体血量跌破百分比触发器（<c>hp-below</c>）。</summary>
    public static EncounterTriggerSpec HpBelow(double hpPercent, uint? entityDataId = null, uint? bnpcNameId = null)
    {
        if (!(hpPercent > 0.0 && hpPercent <= 100.0))
            throw new ArgumentOutOfRangeException(nameof(hpPercent), hpPercent, "HpPercent must be in (0, 100].");

        return new EncounterTriggerSpec(
            "hp-below",
            HpPercent: hpPercent,
            BnpcNameId: bnpcNameId,
            EntityDataId: entityDataId);
    }

    /// <summary>构造技能开始读条触发器（<c>ability-cast</c>，stage=<c>start</c>）。</summary>
    public static EncounterTriggerSpec Cast(uint actionId, uint? entityDataId = null, uint? bnpcNameId = null, int occurrence = 1)
    {
        if (actionId == 0)
            throw new ArgumentOutOfRangeException(nameof(actionId), actionId, "ActionId must be non-zero.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec(
            "ability-cast",
            ActionId: actionId,
            BnpcNameId: bnpcNameId,
            Occurrence: occ > 1 ? occ : null,
            EntityDataId: entityDataId);
    }

    /// <summary>构造技能读条完成触发器（<c>ability-cast</c>，stage=<c>finish</c>）。</summary>
    public static EncounterTriggerSpec CastFinish(uint actionId, uint? entityDataId = null, uint? bnpcNameId = null, int occurrence = 1)
    {
        if (actionId == 0)
            throw new ArgumentOutOfRangeException(nameof(actionId), actionId, "ActionId must be non-zero.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec(
            "ability-cast",
            ActionId: actionId,
            BnpcNameId: bnpcNameId,
            Occurrence: occ > 1 ? occ : null,
            EntityDataId: entityDataId)
        {
            Stage = "finish",
        };
    }

    /// <summary>构造技能效果判定触发器（<c>action-effect</c>）。</summary>
    public static EncounterTriggerSpec Effect(uint actionId, uint? entityDataId = null, uint? bnpcNameId = null, int occurrence = 1)
    {
        if (actionId == 0)
            throw new ArgumentOutOfRangeException(nameof(actionId), actionId, "ActionId must be non-zero.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec(
            "action-effect",
            ActionId: actionId,
            BnpcNameId: bnpcNameId,
            Occurrence: occ > 1 ? occ : null,
            EntityDataId: entityDataId);
    }

    /// <summary>构造实体生成触发器（<c>actor-spawn</c>）。</summary>
    public static EncounterTriggerSpec ActorSpawn(uint nameId = 0, uint? entityDataId = null)
    {
        if (nameId == 0 && entityDataId is null or 0)
            throw new ArgumentException("ActorSpawn requires non-zero nameId or entityDataId.");

        return new EncounterTriggerSpec("actor-spawn", EntityDataId: entityDataId)
        {
            NameId = nameId > 0 ? nameId : null,
        };
    }

    /// <summary>构造实体退场触发器（<c>actor-despawn</c>）。</summary>
    public static EncounterTriggerSpec ActorDespawn(uint nameId = 0, uint? entityDataId = null, bool allCleared = false)
    {
        if (nameId == 0 && entityDataId is null or 0)
            throw new ArgumentException("ActorDespawn requires non-zero nameId or entityDataId.");

        return new EncounterTriggerSpec("actor-despawn", EntityDataId: entityDataId)
        {
            NameId = nameId > 0 ? nameId : null,
            AllCleared = allCleared ? true : null,
        };
    }

    /// <summary>构造实体可选中状态切换触发器（<c>targetable-changed</c>）。</summary>
    public static EncounterTriggerSpec TargetableChanged(bool targetable, uint? entityDataId = null, uint? bnpcNameId = null) =>
        new EncounterTriggerSpec(
            "targetable-changed",
            Targetable: targetable,
            BnpcNameId: bnpcNameId,
            EntityDataId: entityDataId);

    /// <summary>构造 NPC 台词或 Yell 触发器（<c>voice-line</c>）。</summary>
    public static EncounterTriggerSpec VoiceLine(string? text = null, uint? yellId = null)
    {
        if (yellId is 0)
            throw new ArgumentOutOfRangeException(nameof(yellId), yellId, "YellId must be positive.");
        var normalized = string.IsNullOrWhiteSpace(text) ? null : text;
        if (normalized is null && yellId is null)
            throw new ArgumentException("VoiceLine requires non-empty text or positive yellId.");

        return new EncounterTriggerSpec("voice-line")
        {
            Text = normalized,
            YellId = yellId,
        };
    }

    /// <summary>构造状态获得触发器（<c>status-changed</c>，gained=<c>true</c>）。</summary>
    public static EncounterTriggerSpec StatusGained(
        uint statusId,
        uint? minStacks = null,
        uint? entityDataId = null,
        uint? bnpcNameId = null,
        int occurrence = 1)
    {
        if (statusId == 0)
            throw new ArgumentOutOfRangeException(nameof(statusId), statusId, "StatusId must be non-zero.");
        if (minStacks is 0)
            throw new ArgumentOutOfRangeException(nameof(minStacks), minStacks, "MinStacks must be positive.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec(
            "status-changed",
            BnpcNameId: bnpcNameId,
            Occurrence: occ > 1 ? occ : null,
            EntityDataId: entityDataId)
        {
            StatusId = statusId,
            Gained = true,
            MinStacks = minStacks,
        };
    }

    /// <summary>构造状态移除触发器（<c>status-changed</c>，gained=<c>false</c>）。</summary>
    public static EncounterTriggerSpec StatusLost(
        uint statusId,
        uint? minStacks = null,
        uint? entityDataId = null,
        uint? bnpcNameId = null,
        int occurrence = 1)
    {
        if (statusId == 0)
            throw new ArgumentOutOfRangeException(nameof(statusId), statusId, "StatusId must be non-zero.");
        if (minStacks is 0)
            throw new ArgumentOutOfRangeException(nameof(minStacks), minStacks, "MinStacks must be positive.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec(
            "status-changed",
            BnpcNameId: bnpcNameId,
            Occurrence: occ > 1 ? occ : null,
            EntityDataId: entityDataId)
        {
            StatusId = statusId,
            Gained = false,
            MinStacks = minStacks,
        };
    }

    /// <summary>构造头顶标点触发器（<c>headmarker</c>）。</summary>
    public static EncounterTriggerSpec Headmarker(uint iconId, uint? entityDataId = null, uint? bnpcNameId = null, int occurrence = 1)
    {
        if (iconId == 0)
            throw new ArgumentOutOfRangeException(nameof(iconId), iconId, "IconId must be non-zero.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec(
            "headmarker",
            BnpcNameId: bnpcNameId,
            Occurrence: occ > 1 ? occ : null,
            EntityDataId: entityDataId)
        {
            IconId = iconId,
        };
    }

    /// <summary>构造连线触发器（<c>tether</c>）。</summary>
    public static EncounterTriggerSpec Tether(
        uint tetherId,
        bool active = true,
        uint? entityDataId = null,
        uint? bnpcNameId = null,
        int occurrence = 1)
    {
        if (tetherId == 0)
            throw new ArgumentOutOfRangeException(nameof(tetherId), tetherId, "TetherId must be non-zero.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec(
            "tether",
            BnpcNameId: bnpcNameId,
            Occurrence: occ > 1 ? occ : null,
            EntityDataId: entityDataId)
        {
            TetherId = tetherId,
            Active = active,
        };
    }

    /// <summary>构造场地机关变化触发器（<c>map-effect</c>）。</summary>
    public static EncounterTriggerSpec MapEffect(byte index, uint state, int occurrence = 1)
    {
        var occ = ValidateOccurrence(occurrence);
        return new EncounterTriggerSpec("map-effect", Occurrence: occ > 1 ? occ : null)
        {
            Index = index,
            State = state,
        };
    }

    /// <summary>构造副本导演更新触发器（<c>director-update</c>）。</summary>
    public static EncounterTriggerSpec DirectorUpdate(uint updateId, uint? param1 = null, int occurrence = 1)
    {
        if (updateId == 0)
            throw new ArgumentOutOfRangeException(nameof(updateId), updateId, "UpdateId must be non-zero.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec("director-update", Occurrence: occ > 1 ? occ : null)
        {
            UpdateId = updateId,
            Param1 = param1,
        };
    }

    /// <summary>构造动作时间轴播放触发器（<c>action-timeline</c>）。</summary>
    public static EncounterTriggerSpec ActionTimeline(ushort timelineId, uint? entityDataId = null, uint? bnpcNameId = null, int occurrence = 1)
    {
        if (timelineId == 0)
            throw new ArgumentOutOfRangeException(nameof(timelineId), timelineId, "TimelineId must be non-zero.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec(
            "action-timeline",
            BnpcNameId: bnpcNameId,
            Occurrence: occ > 1 ? occ : null,
            EntityDataId: entityDataId)
        {
            TimelineId = timelineId,
        };
    }

    /// <summary>构造场地天气切换触发器（<c>weather-changed</c>）。</summary>
    public static EncounterTriggerSpec WeatherChanged(byte weatherId, int occurrence = 1)
    {
        if (weatherId == 0)
            throw new ArgumentOutOfRangeException(nameof(weatherId), weatherId, "WeatherId must be positive.");
        var occ = ValidateOccurrence(occurrence);

        return new EncounterTriggerSpec("weather-changed", Occurrence: occ > 1 ? occ : null)
        {
            WeatherId = weatherId,
        };
    }

    /// <summary>构造时间轴变量匹配触发器（<c>variable</c>）。</summary>
    public static EncounterTriggerSpec Variable(string variableName, string? variableValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(variableName);
        return new EncounterTriggerSpec("variable", VariableName: variableName, VariableValue: variableValue);
    }

    /// <summary>构造任一子条件成立即触发的组合触发器（<c>any</c>）。</summary>
    public static EncounterTriggerSpec Any(params EncounterTriggerSpec[] children)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (children.Length == 0)
            throw new ArgumentException("Any trigger requires at least one child.", nameof(children));
        for (var i = 0; i < children.Length; i++)
            ArgumentNullException.ThrowIfNull(children[i], nameof(children));

        return new EncounterTriggerSpec("any", Children: children.ToArray());
    }

    /// <summary>构造全部子条件成立才触发的组合触发器（<c>all</c>）。</summary>
    public static EncounterTriggerSpec All(params EncounterTriggerSpec[] children)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (children.Length == 0)
            throw new ArgumentException("All trigger requires at least one child.", nameof(children));
        for (var i = 0; i < children.Length; i++)
            ArgumentNullException.ThrowIfNull(children[i], nameof(children));

        return new EncounterTriggerSpec("all", Children: children.ToArray());
    }

    /// <summary>
    /// 语义辅助：按 <paramref name="entityDataId"/> 判定双 Boss 之一退场（同实例低血量 + 不可选中边沿）。
    /// </summary>
    public static EncounterTriggerSpec Retire(uint entityDataId, double hpPercent = 1.0)
    {
        if (entityDataId == 0)
            throw new ArgumentOutOfRangeException(nameof(entityDataId), entityDataId, "EntityDataId must be non-zero.");

        return All(
            HpBelow(hpPercent, entityDataId: entityDataId),
            TargetableChanged(false, entityDataId: entityDataId));
    }

    /// <summary>
    /// 语义辅助：按 <paramref name="bnpcNameId"/> 判定目标退场（同实例低血量 + 不可选中边沿）。
    /// </summary>
    public static EncounterTriggerSpec RetireByName(uint bnpcNameId, double hpPercent = 1.0)
    {
        if (bnpcNameId == 0)
            throw new ArgumentOutOfRangeException(nameof(bnpcNameId), bnpcNameId, "BnpcNameId must be non-zero.");

        return All(
            HpBelow(hpPercent, bnpcNameId: bnpcNameId),
            TargetableChanged(false, bnpcNameId: bnpcNameId));
    }

    /// <summary>
    /// 语义辅助：带最早时间门控的退场条件（防止开场初期不可选中状态误触发退场）。
    /// </summary>
    public static EncounterTriggerSpec GuardedRetire(long earliestAtMs, uint entityDataId, double hpPercent = 1.0) =>
        All(Time(earliestAtMs), Retire(entityDataId, hpPercent));

    /// <summary>
    /// 语义辅助：将封包类触发器与读条/效果回退触发器组合为 <c>any</c>，构建期即强制校验回退合法性。
    /// </summary>
    public static EncounterTriggerSpec PacketWithFallback(EncounterTriggerSpec packetTrigger, EncounterTriggerSpec fallbackTrigger)
    {
        ArgumentNullException.ThrowIfNull(packetTrigger);
        ArgumentNullException.ThrowIfNull(fallbackTrigger);

        if (!PacketOnlyKinds.Contains(packetTrigger.Kind))
        {
            throw new ArgumentException(
                $"PacketWithFallback requires a packet trigger kind (headmarker|tether|map-effect|director-update|action-timeline), got '{packetTrigger.Kind}'.",
                nameof(packetTrigger));
        }

        if (!ContainsCastOrEffect(fallbackTrigger))
        {
            throw new ArgumentException(
                "PacketWithFallback requires fallbackTrigger to be (or recursively contain) 'ability-cast' or 'action-effect'.",
                nameof(fallbackTrigger));
        }

        return Any(packetTrigger, fallbackTrigger);
    }

    private static bool ContainsCastOrEffect(EncounterTriggerSpec trigger)
    {
        if (trigger.Kind is "ability-cast" or "action-effect")
            return true;

        if (trigger.Children is null)
            return false;

        foreach (var child in trigger.Children)
        {
            if (ContainsCastOrEffect(child))
                return true;
        }

        return false;
    }

    private static int ValidateOccurrence(int occurrence)
    {
        if (occurrence is < 1 or > TimelinePhaseTrigger.MaxOccurrence)
            throw new ArgumentOutOfRangeException(nameof(occurrence), occurrence, $"Occurrence must be in [1, {TimelinePhaseTrigger.MaxOccurrence}].");
        return occurrence;
    }
}
