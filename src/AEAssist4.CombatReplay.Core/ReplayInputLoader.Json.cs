using System.Globalization;
using System.Text.Json;

namespace AEAssist4.CombatReplay;

/// <summary>Reads scalar and enum values from combat log rows.</summary>
public static partial class ReplayInputLoader
{
    /// <summary>Normalize actor kinds shared by local logs and replay fixtures.</summary>
    public static ReplayEntityKind? TryParseEntityKind(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var span = raw.AsSpan().Trim();
        if (EqualsIgnoreCase(span, "player")) return ReplayEntityKind.Player;
        if (EqualsIgnoreCase(span, "boss")) return ReplayEntityKind.Boss;
        if (EqualsIgnoreCase(span, "helper")
            || EqualsIgnoreCase(span, "npc")
            || EqualsIgnoreCase(span, "battlenpc")
            || EqualsIgnoreCase(span, "mechanic"))
        {
            return ReplayEntityKind.Helper;
        }
        if (EqualsIgnoreCase(span, "eventobj")) return ReplayEntityKind.EventObj;
        return null;
    }

    private static ReplayTimelineEventKind? TryParseTimelineEventKind(ReadOnlySpan<char> span)
    {
        if (span.IsEmpty)
            return null;

        if (EqualsIgnoreCase(span, "caststarted") || EqualsIgnoreCase(span, "begincast")) return ReplayTimelineEventKind.CastStarted;
        if (EqualsIgnoreCase(span, "actioneffect") || EqualsIgnoreCase(span, "cast")) return ReplayTimelineEventKind.ActionEffect;
        if (EqualsIgnoreCase(span, "statusapplied") || EqualsIgnoreCase(span, "applybuff") || EqualsIgnoreCase(span, "applydebuff"))
            return ReplayTimelineEventKind.StatusApplied;
        if (EqualsIgnoreCase(span, "statusremoved") || EqualsIgnoreCase(span, "removebuff") || EqualsIgnoreCase(span, "removedebuff"))
            return ReplayTimelineEventKind.StatusRemoved;
        if (EqualsIgnoreCase(span, "headmarker") || EqualsIgnoreCase(span, "icon")) return ReplayTimelineEventKind.Headmarker;
        if (EqualsIgnoreCase(span, "tether")) return ReplayTimelineEventKind.Tether;
        if (EqualsIgnoreCase(span, "tetherbroken") || EqualsIgnoreCase(span, "untether") || EqualsIgnoreCase(span, "untethered"))
            return ReplayTimelineEventKind.TetherBroken;
        if (EqualsIgnoreCase(span, "castfinished")) return ReplayTimelineEventKind.CastFinished;
        if (EqualsIgnoreCase(span, "castcancelled") || EqualsIgnoreCase(span, "castcanceled")) return ReplayTimelineEventKind.CastCancelled;
        if (EqualsIgnoreCase(span, "eventobjectstate") || EqualsIgnoreCase(span, "estate")) return ReplayTimelineEventKind.EventObjectState;
        if (EqualsIgnoreCase(span, "eventobjectanimation") || EqualsIgnoreCase(span, "eanim")) return ReplayTimelineEventKind.EventObjectAnimation;
        if (EqualsIgnoreCase(span, "eventvfx") || EqualsIgnoreCase(span, "vfx")) return ReplayTimelineEventKind.EventVfx;
        if (EqualsIgnoreCase(span, "directorupdate")) return ReplayTimelineEventKind.DirectorUpdate;
        if (EqualsIgnoreCase(span, "legacymapeffect")) return ReplayTimelineEventKind.LegacyMapEffect;
        if (EqualsIgnoreCase(span, "npcyell") || EqualsIgnoreCase(span, "yell")) return ReplayTimelineEventKind.NpcYell;
        if (EqualsIgnoreCase(span, "mapeffect")) return ReplayTimelineEventKind.MapEffect;
        if (EqualsIgnoreCase(span, "eventobjspawn") || EqualsIgnoreCase(span, "actorcreated")) return ReplayTimelineEventKind.EventObjSpawn;
        if (EqualsIgnoreCase(span, "eventobjdespawn") || EqualsIgnoreCase(span, "actordestroyed")) return ReplayTimelineEventKind.EventObjDespawn;
        if (EqualsIgnoreCase(span, "playactiontimeline")) return ReplayTimelineEventKind.PlayActionTimeline;
        if (EqualsIgnoreCase(span, "weatherchanged") || EqualsIgnoreCase(span, "weather")) return ReplayTimelineEventKind.WeatherChanged;
        if (EqualsIgnoreCase(span, "targetabilitychanged") || EqualsIgnoreCase(span, "targetabilityupdate"))
            return ReplayTimelineEventKind.TargetabilityChanged;
        if (EqualsIgnoreCase(span, "damage")) return ReplayTimelineEventKind.Damage;
        if (EqualsIgnoreCase(span, "death")) return ReplayTimelineEventKind.Death;
        return null;
    }

    private static string? GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    /// <summary>Read signed, unsigned or decimal-string actor IDs without losing high bits.</summary>
    public static long GetActorId(JsonElement obj, string prop, long fallback)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
            return fallback;
        if (el.ValueKind == JsonValueKind.Number)
        {
            if (el.TryGetInt64(out var v))
                return v;
            if (el.TryGetUInt64(out var uv))
                return unchecked((long)uv);
            return fallback;
        }
        if (el.ValueKind == JsonValueKind.String)
        {
            var s = el.GetString();
            if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
                return sv;
            if (ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var suv))
                return unchecked((long)suv);
        }
        return fallback;
    }

    private static long? GetNullableActorId(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        if (el.ValueKind == JsonValueKind.Number)
        {
            if (el.TryGetInt64(out var v))
                return v;
            if (el.TryGetUInt64(out var uv))
                return unchecked((long)uv);
            return null;
        }
        if (el.ValueKind == JsonValueKind.String)
        {
            var s = el.GetString();
            if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
                return sv;
            if (ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var suv))
                return unchecked((long)suv);
        }
        return null;
    }

    private static long GetInt64(JsonElement obj, string prop, long fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var v))
            return v;
        if (el.ValueKind == JsonValueKind.String && long.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
            return sv;
        return fallback;
    }

    private static long? GetNullableInt64(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var v))
            return v;
        if (el.ValueKind == JsonValueKind.String && long.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
            return sv;
        return null;
    }

    private static int? GetNullableInt32(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        if (el.ValueKind == JsonValueKind.Number)
        {
            if (el.TryGetInt32(out var v))
                return v;
            if (el.TryGetInt64(out var lv))
                return (int)Math.Clamp(lv, int.MinValue, int.MaxValue);
            return null;
        }
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
            return sv;
        return null;
    }

    private static uint? GetNullableUInt32(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        if (el.ValueKind == JsonValueKind.Number)
        {
            if (el.TryGetUInt32(out var v))
                return v;
            if (el.TryGetInt64(out var lv) && lv >= 0)
                return (uint)Math.Min(uint.MaxValue, lv);
            return null;
        }
        if (el.ValueKind == JsonValueKind.String)
        {
            var s = el.GetString();
            if (uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
                return sv;
            if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var slv) && slv >= 0)
                return (uint)Math.Min(uint.MaxValue, slv);
        }
        return null;
    }

    private static uint GetUInt32(JsonElement obj, string prop, uint fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number)
        {
            if (el.TryGetUInt32(out var v))
                return v;
            if (el.TryGetInt64(out var lv) && lv >= 0)
                return (uint)Math.Min(uint.MaxValue, lv);
            return fallback;
        }
        if (el.ValueKind == JsonValueKind.String)
        {
            var s = el.GetString();
            if (uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
                return sv;
            if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var slv) && slv >= 0)
                return (uint)Math.Min(uint.MaxValue, slv);
        }
        return fallback;
    }

    private static ulong GetUInt64(JsonElement obj, string prop, ulong fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetUInt64(out var v))
            return v;
        if (el.ValueKind == JsonValueKind.String && ulong.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
            return sv;
        return fallback;
    }

    private static float GetFloat(JsonElement obj, string prop, float fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out var v) && float.IsFinite(v))
            return v;
        if (el.ValueKind == JsonValueKind.String
            && float.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sv)
            && float.IsFinite(sv))
            return sv;
        return fallback;
    }

    private static float? GetNullableFloat(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out var v) && float.IsFinite(v))
            return v;
        if (el.ValueKind == JsonValueKind.String
            && float.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sv)
            && float.IsFinite(sv))
            return sv;
        return null;
    }

    private static bool GetBool(JsonElement obj, string prop, bool fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.True)
            return true;
        if (el.ValueKind == JsonValueKind.False)
            return false;
        return fallback;
    }
}
