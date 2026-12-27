using System.Globalization;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>跨版本基础事实回归项严重级别。</summary>
internal enum FactDiffSeverity
{
    Regression = 0,
    Warning = 1
}

/// <summary>单条跨版本基础事实差异记录。</summary>
internal sealed record FactDiffFinding(
    FactDiffSeverity Severity,
    string RuleCode,
    string DutyKey,
    string StageName,
    string Message,
    string BaseValue,
    string HeadValue);

/// <summary>跨版本基础事实对比汇总报告。</summary>
internal sealed class FactDiffReport
{
    public string GeneratedAtUtc { get; init; } = DateTime.UtcNow.ToString("O");
    public int DutiesCompared { get; set; }
    public int StagesCompared { get; set; }
    public int OidsVerified { get; set; }
    public int ArenasVerified { get; set; }
    public int AoesVerified { get; set; }
    public int SpreadStacksVerified { get; set; }
    public int KnockbacksVerified { get; set; }
    public int GazesVerified { get; set; }
    public int TowersVerified { get; set; }
    public int VoidzonesVerified { get; set; }
    public int StayMovesVerified { get; set; }
    public int CombatHintsVerified { get; set; }
    public List<FactDiffFinding> Findings { get; } = [];

    public int RegressionCount => Findings.Count(f => f.Severity == FactDiffSeverity.Regression);
    public int WarningCount => Findings.Count(f => f.Severity == FactDiffSeverity.Warning);
}

/// <summary>
/// 纯内存 AE4 跨版本基础事实回归比对器：对比两个 <c>data/packs/_official/duties</c> 版本之间的全部 Boss 阶段事实。
/// </summary>
internal static class Ae4FactDiffer
{
    private const float GeometryTol = 0.01f;
    private const float RotationTol = 0.005f;
    private const uint MinTrackedUIntId = 100u;

    /// <summary>对比单副本基线阶段列表与目标阶段列表。</summary>
    public static void CompareDutyStages(
        string dutyKey,
        IReadOnlyList<Ae4StageFact> baseStages,
        IReadOnlyList<Ae4StageFact> headStages,
        FactDiffReport report)
    {
        report.DutiesCompared++;

        var matchedHeadIndices = new HashSet<int>();
        foreach (var bStage in baseStages)
        {
            var hIdx = FindMatchingHeadStage(bStage, baseStages.Count, headStages, matchedHeadIndices);
            if (hIdx < 0)
            {
                report.Findings.Add(new FactDiffFinding(
                    FactDiffSeverity.Regression,
                    "REG_MISSING_STAGE",
                    dutyKey,
                    bStage.StageName,
                    $"Stage '{bStage.StageName}' exists in base but is missing in head.",
                    bStage.StageName,
                    "<missing>"));
                continue;
            }

            matchedHeadIndices.Add(hIdx);
            CompareStage(dutyKey, bStage, headStages[hIdx], report);
        }
    }

    private static int FindMatchingHeadStage(
        Ae4StageFact baseStage,
        int baseStageCount,
        IReadOnlyList<Ae4StageFact> headStages,
        HashSet<int> matched)
    {
        for (var i = 0; i < headStages.Count; i++)
        {
            if (matched.Contains(i))
                continue;
            if (string.Equals(headStages[i].StageName, baseStage.StageName, StringComparison.Ordinal))
                return i;
        }

        if (baseStageCount == 1 && headStages.Count == 1 && !matched.Contains(0))
            return 0;

        return -1;
    }

    private static void CompareStage(string dutyKey, Ae4StageFact b, Ae4StageFact h, FactDiffReport report)
    {
        report.StagesCompared++;

        // 1. Registered Boss OIDs
        foreach (var oid in b.RegisteredOids)
        {
            if (h.RegisteredOids.Contains(oid))
            {
                report.OidsVerified++;
                continue;
            }
            report.Findings.Add(new FactDiffFinding(
                FactDiffSeverity.Regression,
                "REG_MISSING_OID",
                dutyKey,
                b.StageName,
                $"Registered boss OID 0x{oid:X} ({oid}) is missing in head.",
                oid.ToString(CultureInfo.InvariantCulture),
                "<missing>"));
        }

        // 2. Base Arena bounds
        if (b.Arena.ArenaResolved)
        {
            var ba = b.Arena;
            var ha = h.Arena;
            var arenaOk = ha.ArenaResolved
                && ha.Kind == ba.Kind
                && (!ba.CenterResolved || (ha.CenterResolved
                    && MathF.Abs(ha.CenterXZ.X - ba.CenterXZ.X) <= GeometryTol
                    && MathF.Abs(ha.CenterXZ.Y - ba.CenterXZ.Y) <= GeometryTol))
                && MathF.Abs(ha.HalfWidthOrRadius - ba.HalfWidthOrRadius) <= GeometryTol
                && MathF.Abs(ha.HalfLength - ba.HalfLength) <= GeometryTol
                && MathF.Abs(ha.RotationRad - ba.RotationRad) <= RotationTol
                && !(ba.IsDynamic && !ha.IsDynamic);

            if (arenaOk)
            {
                report.ArenasVerified++;
            }
            else
            {
                report.Findings.Add(new FactDiffFinding(
                    FactDiffSeverity.Regression,
                    "REG_ARENA_MISMATCH",
                    dutyKey,
                    b.StageName,
                    "Base arena bounds changed or lost dynamic flag between base and head.",
                    FormatArena(ba),
                    FormatArena(ha)));
            }
        }

        // 3. AoE facts (ActionId, Shape, OriginSource, IsCharge, Param1..3)
        CompareMultiset(
            b.AoeFacts,
            h.AoeFacts,
            AoeMatches,
            dutyKey,
            b.StageName,
            "REG_AOE_MISMATCH",
            FormatAoe,
            () => report.AoesVerified++,
            report);

        // 4. Spread/Stack/LineStack/BaitAway/SharedTankbuster facts
        CompareMultiset(
            b.SpreadStackFacts,
            h.SpreadStackFacts,
            SpreadStackMatches,
            dutyKey,
            b.StageName,
            "REG_SPREAD_STACK_MISMATCH",
            s => $"{s.Kind}(aid={s.ActionId},icon={s.IconId},r={s.Radius:0.###},in={s.InnerRadius:0.###},hw={s.HalfWidth:0.###})",
            () => report.SpreadStacksVerified++,
            report);

        // 5. Knockback/DrawIn facts
        CompareMultiset(
            b.KnockbackFacts,
            h.KnockbackFacts,
            (x, y) => x.ActionId == y.ActionId
                && x.IsRadial == y.IsRadial
                && x.IsDrawIn == y.IsDrawIn
                && x.IgnoreImmunes == y.IgnoreImmunes
                && MathF.Abs(x.Distance - y.Distance) <= GeometryTol,
            dutyKey,
            b.StageName,
            "REG_KNOCKBACK_MISMATCH",
            k => $"KB(aid={k.ActionId},dist={k.Distance:0.###},radial={k.IsRadial},drawIn={k.IsDrawIn},ignoreImm={k.IgnoreImmunes})",
            () => report.KnockbacksVerified++,
            report);

        // 6. Gaze facts
        CompareMultiset(
            b.GazeFacts,
            h.GazeFacts,
            (x, y) => x.ActionId == y.ActionId && x.Inverted == y.Inverted,
            dutyKey,
            b.StageName,
            "REG_GAZE_MISMATCH",
            g => $"Gaze(aid={g.ActionId},inv={g.Inverted})",
            () => report.GazesVerified++,
            report);

        // 7. Tower facts
        CompareMultiset(
            b.TowerFacts,
            h.TowerFacts,
            (x, y) => x.ActionId == y.ActionId
                && x.MinSoakers == y.MinSoakers
                && x.MaxSoakers == y.MaxSoakers
                && MathF.Abs(x.Radius - y.Radius) <= GeometryTol,
            dutyKey,
            b.StageName,
            "REG_TOWER_MISMATCH",
            t => $"Tower(aid={t.ActionId},r={t.Radius:0.###},soak={t.MinSoakers}..{t.MaxSoakers})",
            () => report.TowersVerified++,
            report);

        // 8. Voidzone facts
        CompareMultiset(
            b.VoidzoneFacts,
            h.VoidzoneFacts,
            VoidzoneMatches,
            dutyKey,
            b.StageName,
            "REG_VOIDZONE_MISMATCH",
            v => $"Voidzone(aid={v.ActionId},r={v.Radius:0.###},oids=[{string.Join(',', v.ObjectDataIds)}])",
            () => report.VoidzonesVerified++,
            report);

        // 9. Kinematics / StayMove polarity facts (flattened per (Kind, StatusId, Role))
        var bKine = FlattenKinematics(b.KinematicsStatusFacts);
        var hKine = FlattenKinematics(h.KinematicsStatusFacts);
        CompareMultiset(
            bKine,
            hKine,
            (x, y) => string.Equals(x.Kind, y.Kind, StringComparison.Ordinal)
                && x.StatusId == y.StatusId
                && x.Role == y.Role,
            dutyKey,
            b.StageName,
            "REG_STAYMOVE_MISMATCH",
            k => $"{k.Kind}(sid={k.StatusId},role={k.Role})",
            () => report.StayMovesVerified++,
            report);

        // 10. Combat hints (Kind, ActionId, StatusId, Severity, HintCode)
        CompareMultiset(
            b.CombatHintFacts,
            h.CombatHintFacts,
            (x, y) => string.Equals(x.Kind, y.Kind, StringComparison.Ordinal)
                && x.ActionId == y.ActionId
                && x.StatusId == y.StatusId
                && x.Severity == y.Severity
                && string.Equals(x.HintCode, y.HintCode, StringComparison.Ordinal),
            dutyKey,
            b.StageName,
            "REG_COMBAT_HINT_MISMATCH",
            c => $"Hint({c.Kind},aid={c.ActionId},sid={c.StatusId},sev={c.Severity},code={c.HintCode})",
            () => report.CombatHintsVerified++,
            report);

        // 11. Tracked uint IDs >= 100 warning check
        foreach (var id in b.AllReferencedUIntIds)
        {
            if (id < MinTrackedUIntId)
                continue;
            if (!h.AllReferencedUIntIds.Contains(id))
            {
                report.Findings.Add(new FactDiffFinding(
                    FactDiffSeverity.Warning,
                    "WARN_MISSING_UINT_ID",
                    dutyKey,
                    b.StageName,
                    $"Referenced uint ID {id} (0x{id:X}) disappeared from stage.",
                    id.ToString(CultureInfo.InvariantCulture),
                    "<missing>"));
            }
        }
    }

    private static void CompareMultiset<T>(
        IReadOnlyList<T> baseItems,
        IReadOnlyList<T> headItems,
        Func<T, T, bool> matches,
        string dutyKey,
        string stageName,
        string ruleCode,
        Func<T, string> format,
        Action onVerified,
        FactDiffReport report)
    {
        var used = headItems.Count > 0 ? new bool[headItems.Count] : [];
        for (var i = 0; i < baseItems.Count; i++)
        {
            var bi = baseItems[i];
            var found = -1;
            for (var j = 0; j < headItems.Count; j++)
            {
                if (!used[j] && matches(bi, headItems[j]))
                {
                    found = j;
                    break;
                }
            }

            if (found >= 0)
            {
                used[found] = true;
                onVerified();
                continue;
            }

            report.Findings.Add(new FactDiffFinding(
                FactDiffSeverity.Regression,
                ruleCode,
                dutyKey,
                stageName,
                $"Base fact missing or mutated in head: {format(bi)}",
                format(bi),
                "<missing-or-mutated>"));
        }
    }

    private static bool AoeMatches(FactAoe x, FactAoe y)
    {
        var effectiveShapeX = x.IsCharge ? "Rect" : x.Shape;
        var effectiveShapeY = y.IsCharge ? "Rect" : y.Shape;
        return x.ActionId == y.ActionId
            && string.Equals(effectiveShapeX, effectiveShapeY, StringComparison.Ordinal)
            && string.Equals(x.OriginSource, y.OriginSource, StringComparison.Ordinal)
            && x.IsCharge == y.IsCharge
            && MathF.Abs(x.Param1 - y.Param1) <= GeometryTol
            && MathF.Abs(x.Param2 - y.Param2) <= GeometryTol
            && MathF.Abs(x.Param3 - y.Param3) <= GeometryTol;
    }

    private static bool SpreadStackMatches(FactSpreadStack x, FactSpreadStack y) =>
        string.Equals(x.Kind, y.Kind, StringComparison.Ordinal)
        && x.ActionId == y.ActionId
        && x.IconId == y.IconId
        && MathF.Abs(x.Radius - y.Radius) <= GeometryTol
        && MathF.Abs(x.InnerRadius - y.InnerRadius) <= GeometryTol
        && MathF.Abs(x.HalfWidth - y.HalfWidth) <= GeometryTol;

    private static bool VoidzoneMatches(FactVoidzone x, FactVoidzone y)
    {
        if (x.ActionId != y.ActionId || MathF.Abs(x.Radius - y.Radius) > GeometryTol)
            return false;
        if (x.ObjectDataIds.Length != y.ObjectDataIds.Length)
            return false;
        for (var i = 0; i < x.ObjectDataIds.Length; i++)
        {
            if (Array.IndexOf(y.ObjectDataIds, x.ObjectDataIds[i]) < 0)
                return false;
        }
        return true;
    }

    private readonly record struct FlatKinematics(string Kind, uint StatusId, StayMoveRole Role);

    private static List<FlatKinematics> FlattenKinematics(IReadOnlyList<FactKinematicsStatus> items)
    {
        var list = new List<FlatKinematics>();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            for (var s = 0; s < item.StatusIds.Length; s++)
            {
                var sid = item.StatusIds[s];
                if (sid == 0u)
                    continue;
                var role = s < item.Roles.Length ? item.Roles[s] : StayMoveRole.Unknown;
                list.Add(new FlatKinematics(item.Kind, sid, role));
            }
        }
        return list;
    }

    private static string FormatArena(FactArena a) =>
        $"{a.Kind}(resolved={a.ArenaResolved},cx={a.CenterXZ.X:0.###},cz={a.CenterXZ.Y:0.###},p1={a.HalfWidthOrRadius:0.###},p2={a.HalfLength:0.###},rot={a.RotationRad:0.####},dyn={a.IsDynamic})";

    private static string FormatAoe(FactAoe a) =>
        $"Aoe(aid={a.ActionId},shape={a.Shape},origin={a.OriginSource},charge={a.IsCharge},p1={a.Param1:0.###},p2={a.Param2:0.###},p3={a.Param3:0.###})";
}
