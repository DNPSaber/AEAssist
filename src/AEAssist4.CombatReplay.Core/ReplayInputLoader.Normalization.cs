namespace AEAssist4.CombatReplay;

/// <summary>Normalizes FFLogs coordinates, statuses and encounter identities.</summary>
public static partial class ReplayInputLoader
{
    private static float ResolveCoordinateScale(IReadOnlyList<FflogsEncounterEvent> windowEvents, ReplayAugmentDocument? augment)
    {
        if (augment?.CoordinateScale is { } explicitScale && float.IsFinite(explicitScale) && explicitScale > 0f)
            return explicitScale;

        for (var i = 0; i < windowEvents.Count; i++)
        {
            var e = windowEvents[i];
            if (e.ResolvedX is { } x && float.IsFinite(x) && MathF.Abs(x) > 500f)
                return 0.01f;
            if (e.ResolvedPlaneZ is { } z && float.IsFinite(z) && MathF.Abs(z) > 500f)
                return 0.01f;
            if (e.TargetResources?.X is { } tx && float.IsFinite(tx) && MathF.Abs(tx) > 500f)
                return 0.01f;
            if (e.TargetResources?.Y is { } ty && float.IsFinite(ty) && MathF.Abs(ty) > 500f)
                return 0.01f;
        }

        return 1.0f;
    }

    private static float? SanitizeFinite(float? raw)
        => raw is { } v && float.IsFinite(v) ? v : null;

    private static float? SanitizeFiniteScaled(float? raw, float scale)
    {
        if (raw is not { } v || !float.IsFinite(v) || !float.IsFinite(scale))
            return null;
        var scaled = v * scale;
        return float.IsFinite(scaled) ? scaled : null;
    }

    private static float SanitizeFiniteValue(float raw, float fallback = 0f)
        => float.IsFinite(raw) ? raw : fallback;

    private static long SaturatingSubtract(long a, long b)
    {
        if (b < 0 && a > long.MaxValue + b)
            return long.MaxValue;
        if (b > 0 && a < long.MinValue + b)
            return long.MinValue;
        return a - b;
    }

    private static string StripBom(string text)
        => text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;

    private static bool EqualsIgnoreCase(ReadOnlySpan<char> span, ReadOnlySpan<char> literal)
        => span.Equals(literal, StringComparison.OrdinalIgnoreCase);

    private static float DetectFacingScale(IReadOnlyList<FflogsEncounterEvent> events)
    {
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e.ResolvedFacing is { } f && float.IsFinite(f) && MathF.Abs(f) > MathF.Tau)
                return 0.01f;
            if (e.TargetResources?.Facing is { } tf && float.IsFinite(tf) && MathF.Abs(tf) > MathF.Tau)
                return 0.01f;
        }

        return 1.0f;
    }

    /// <summary>归一化 FFLogs 状态 ID（去除 <c>+1,000,000</c> 偏移）。</summary>
    internal static uint NormalizeFflogsStatusId(uint rawId) => rawId >= 1_000_000u ? rawId - 1_000_000u : rawId;

    private static float WrapSignedPi(float rad)
    {
        var wrapped = MathF.IEEERemainder(rad, MathF.Tau);
        return float.IsFinite(wrapped) ? wrapped : 0f;
    }

    private static float? NormalizeFacing(float? raw, float facingScale)
    {
        if (!raw.HasValue || !float.IsFinite(raw.Value))
            return null;

        return WrapSignedPi(MathF.PI * 0.5f - (raw.Value * facingScale));
    }

    private static uint ResolveTerritoryFromEncounterId(int encounterId) => encounterId switch
    {
        // Ultimates (verified via cn.fflogs.com worldData.zones & gameZone.id)
        1039 or 1047 or 1060 or 1073 or 280 => 733u, // UCOB
        1042 or 1048 or 1061 or 1074 => 777u,         // UWU
        1050 or 1062 or 1075 => 887u,                 // TEA
        1065 or 1076 => 968u,                         // DSR / DSW2
        1068 or 1077 => 1122u,                        // TOP
        1079 => 1238u,                                // FRU
        1085 => 1363u,                                // DMAD

        // 7.x Savage (m1s-m12s)
        93 => 1226u,  // m1s
        94 => 1228u,  // m2s
        95 => 1230u,  // m3s
        96 => 1232u,  // m4s
        97 => 1257u,  // m5s
        98 => 1259u,  // m6s
        99 => 1261u,  // m7s
        100 => 1263u, // m8s
        101 => 1321u, // m9s
        102 => 1323u, // m10s
        103 => 1325u, // m11s
        104 or 105 => 1327u, // m12s P1 / P2

        // 7.x Extreme
        1071 => 1196u, // ex70a
        1072 => 1201u, // ex70b
        1078 => 1243u, // ex71
        1080 => 1271u, // ex72
        1081 => 1296u, // ex73
        1082 => 1306u, // ex_mh
        1083 => 1308u, // ex74
        1084 => 1362u, // ex75

        // Other 7.x high-end
        2061 => 1241u, // ch01 Chaotic
        4548 => 1311u, // q1 Eminent Grief
        3013 => 1372u, // un5 Unreal Shinryu
        _ => 0u,
    };

    private static ReplayTimelineEvent WithHp(ReplayTimelineEvent timelineEvent, FflogsEncounterEvent source)
    {
        if (source.ResolvedSourceHp is null
            && source.ResolvedSourceMaxHp is null
            && source.ResolvedTargetHp is null
            && source.ResolvedTargetMaxHp is null)
            return timelineEvent;

        return timelineEvent with
        {
            SourceHp = source.ResolvedSourceHp,
            SourceMaxHp = source.ResolvedSourceMaxHp,
            TargetHp = source.ResolvedTargetHp,
            TargetMaxHp = source.ResolvedTargetMaxHp,
        };
    }
}
