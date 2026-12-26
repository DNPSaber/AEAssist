using System.Globalization;
using System.Text;

namespace AEAssist4.DutyDataGen.Deathwall;

/// <summary>
/// 将挖掘报告导出为带 <c>[Unverified]</c> 标记的 C# <c>ArenaBoundsSpec</c> 与 <c>MapEffect</c> 蓝图片段。
/// </summary>
public static class DeathwallCSharpEmitter
{
    /// <summary>生成可被 Roslyn 解析且通过不变量检查的 C# 蓝图片段。</summary>
    public static string Emit(DeathwallMiningReport report, string? classNameOverride = null)
    {
        ArgumentNullException.ThrowIfNull(report);

        var className = SanitizeIdentifier(
            string.IsNullOrWhiteSpace(classNameOverride) ? $"{report.DutyKey}_MinedDeathwall" : classNameOverride);

        var sb = new StringBuilder(2048);
        sb.AppendLine("// [Unverified] Auto-mined by AEAssist4.DutyDataGen mine-deathwall.");
        sb.AppendLine("// Review every coordinate, radius, rotation, and MapEffect rule before integrating into production scripts.");
        sb.AppendLine(FormattableString.Invariant($"// DutyKey: {report.DutyKey} | TerritoryId: {report.TerritoryId} | InputFights: {report.InputFightCount}"));
        sb.AppendLine(FormattableString.Invariant($"// BaseArena Confidence: {report.BaseArena.Confidence} ({report.BaseArena.ConfidenceReason})"));
        sb.AppendLine();
        sb.AppendLine("using System.Numerics;");
        sb.AppendLine("using AEAssist4.Mechanics;");
        sb.AppendLine();
        sb.AppendLine("namespace AEAssist4.Generated.DeathwallCandidates;");
        sb.AppendLine();
        sb.AppendLine($"/// <summary>[Unverified] Mined arena bounds and MapEffect transitions for {EscapeXml(report.DutyKey)}.</summary>");
        sb.AppendLine($"public static class {className}");
        sb.AppendLine("{");

        var baseCluster = report.Clusters.FirstOrDefault(static c => c.IsBaseArena) ?? report.Clusters.FirstOrDefault();
        var baseBounds = baseCluster?.Candidate ?? report.BaseArena;
        sb.AppendLine($"    // [Unverified] {FormatCandidateComment(baseCluster?.ClusterId ?? "arena_0", baseCluster?.PositiveSampleCount ?? 0, baseCluster?.NegativeSampleCount ?? 0, baseBounds)}");
        sb.AppendLine($"    public static readonly ArenaBoundsSpec BaseArena = {FormatBoundsSpec(baseBounds)};");

        // 收集非 NoChange 的有效 MapEffect 规则及其引用的目标簇。
        var activeRules = report.MapEffectRules
            .Where(static r => r.TransitionKind != MapEffectTransitionKind.NoChange)
            .ToList();

        var fieldNameByClusterId = new Dictionary<string, string>(StringComparer.Ordinal);
        if (baseCluster is not null)
            fieldNameByClusterId[baseCluster.ClusterId] = "BaseArena";

        var clusterById = report.Clusters.ToDictionary(static c => c.ClusterId, StringComparer.Ordinal);
        var altIndex = 1;
        foreach (var rule in activeRules)
        {
            if (rule.TransitionKind == MapEffectTransitionKind.Reset)
                continue;
            if (fieldNameByClusterId.ContainsKey(rule.ToClusterId))
                continue;
            if (!clusterById.TryGetValue(rule.ToClusterId, out var targetCluster))
                continue;

            var fieldName = $"Arena{altIndex++}";
            fieldNameByClusterId[targetCluster.ClusterId] = fieldName;
            sb.AppendLine();
            sb.AppendLine($"    // [Unverified] {FormatCandidateComment(targetCluster.ClusterId, targetCluster.PositiveSampleCount, targetCluster.NegativeSampleCount, targetCluster.Candidate)}");
            sb.AppendLine($"    public static readonly ArenaBoundsSpec {fieldName} = {FormatBoundsSpec(targetCluster.Candidate)};");
        }

        if (activeRules.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("    /// <summary>[Unverified] Candidate MapEffect-driven arena modifier component.</summary>");
            sb.AppendLine("    public sealed class MinedDeathwallArenaComponent(EncounterModule module) : EncounterComponent(module)");
            sb.AppendLine("    {");
            sb.AppendLine("        private const ushort ModifierId = 100;");
            sb.AppendLine("        private const short ModifierPriority = 20;");
            sb.AppendLine();
            sb.AppendLine("        /// <inheritdoc />");
            sb.AppendLine("        public override void Reset() => Module.ClearArenaModifier(ModifierId);");
            sb.AppendLine();
            sb.AppendLine("        /// <inheritdoc />");
            sb.AppendLine("        public override void OnMapEffect(in MapEffectEvent mapEffect)");
            sb.AppendLine("        {");

            // 按 (Index, State) 去重输出分支（若有相同键，优先非 Reset 或首次出现规则）。
            var emittedKeys = new HashSet<MapEffectKey>();
            var first = true;
            foreach (var rule in activeRules)
            {
                var key = new MapEffectKey(rule.Index, rule.State);
                if (!emittedKeys.Add(key))
                    continue;

                var keyword = first ? "if" : "else if";
                first = false;
                sb.AppendLine(FormattableString.Invariant(
                    $"            {keyword} (mapEffect.Index == {rule.Index} && mapEffect.State == 0x{rule.State:X8}u)"));
                sb.AppendLine("            {");
                sb.AppendLine(FormattableString.Invariant(
                    $"                // [Unverified] {rule.TransitionKind}: {rule.FromClusterId} -> {rule.ToClusterId} (observed={rule.ObservedTransitions})"));

                if (rule.TransitionKind == MapEffectTransitionKind.Reset)
                {
                    sb.AppendLine("                Module.ClearArenaModifier(ModifierId);");
                }
                else if (fieldNameByClusterId.TryGetValue(rule.ToClusterId, out var fieldName))
                {
                    sb.AppendLine($"                Module.SetArenaModifier(ModifierId, ModifierPriority, ArenaModifierOp.ReplaceOuter, {fieldName});");
                }

                sb.AppendLine("            }");
            }

            sb.AppendLine("        }");
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string FormatCandidateComment(string clusterId, int positives, int negatives, MinedBoundsCandidate c)
    {
        var outerText = c.OuterBoundYalms.HasValue ? FormatFloat(c.OuterBoundYalms.Value) : "none";
        var gapText = c.GapYalms.HasValue ? FormatFloat(c.GapYalms.Value) : "none";
        if (c.Shape == DeathwallGeometryKind.Rect)
        {
            var hwIn = c.InnerHalfWidthYalms ?? c.InnerBoundYalms;
            var hlIn = c.InnerHalfLengthYalms ?? c.InnerBoundYalms;
            var hwOut = c.OuterHalfWidthYalms.HasValue ? FormatFloat(c.OuterHalfWidthYalms.Value) : "none";
            var hlOut = c.OuterHalfLengthYalms.HasValue ? FormatFloat(c.OuterHalfLengthYalms.Value) : "none";
            return FormattableString.Invariant(
                $"{clusterId}: Rect | In=({FormatFloat(hwIn)}, {FormatFloat(hlIn)}) Out=({hwOut}, {hlOut}) Gap={gapText} | Pos={positives} Neg={negatives} | Conf={c.Confidence}");
        }

        return FormattableString.Invariant(
            $"{clusterId}: Circle | R_in={FormatFloat(c.InnerBoundYalms)} R_out={outerText} Gap={gapText} | Pos={positives} Neg={negatives} | Conf={c.Confidence}");
    }

    private static string FormatBoundsSpec(MinedBoundsCandidate c)
    {
        var cx = FormatFloatLiteral(c.CenterX);
        var cz = FormatFloatLiteral(c.CenterZ);
        if (c.Shape == DeathwallGeometryKind.Rect)
        {
            var hw = MathF.Max(0.1f, c.RecommendedHalfWidthYalms ?? c.InnerHalfWidthYalms ?? c.RecommendedRadiusYalms);
            var hl = MathF.Max(0.1f, c.RecommendedHalfLengthYalms ?? c.InnerHalfLengthYalms ?? c.RecommendedRadiusYalms);
            if (MathF.Abs(c.RotationRad) < 1e-4f)
                return $"ArenaBoundsSpec.Rect(new Vector2({cx}, {cz}), {FormatFloatLiteral(hw)}, {FormatFloatLiteral(hl)})";

            return $"ArenaBoundsSpec.Rect(new Vector2({cx}, {cz}), {FormatFloatLiteral(hw)}, {FormatFloatLiteral(hl)}, {FormatFloatLiteral(c.RotationRad, 4)})";
        }

        var r = MathF.Max(0.1f, c.RecommendedRadiusYalms);
        return $"ArenaBoundsSpec.Circle(new Vector2({cx}, {cz}), {FormatFloatLiteral(r)})";
    }

    private static string FormatFloat(float value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string FormatFloatLiteral(float value, int decimals = 2)
    {
        var fmt = decimals == 4 ? "0.####" : "0.##";
        var s = value.ToString(fmt, CultureInfo.InvariantCulture);
        if (!s.Contains('.') && !s.Contains('E') && !s.Contains('e'))
            return s + "f";
        return s + "f";
    }

    private static string SanitizeIdentifier(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "MinedDeathwall";

        var sb = new StringBuilder(raw.Length);
        var upperNext = true;
        for (var i = 0; i < raw.Length; i++)
        {
            var ch = raw[i];
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(upperNext ? char.ToUpperInvariant(ch) : ch);
                upperNext = false;
            }
            else
            {
                upperNext = true;
            }
        }

        if (sb.Length == 0)
            return "MinedDeathwall";
        if (char.IsDigit(sb[0]))
            sb.Insert(0, '_');
        return sb.ToString();
    }

    private static string EscapeXml(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal)
             .Replace("<", "&lt;", StringComparison.Ordinal)
             .Replace(">", "&gt;", StringComparison.Ordinal);
}
