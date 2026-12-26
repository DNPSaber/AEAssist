using System.Globalization;
using System.Text;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// 将解析后的 BossModReborn 模块输出为纯 C#、纯 ASCII、零 TODO 的单文件
/// <see cref="EcsEncounterModule"/>（单 Boss）或 <see cref="MultiBossEncounterScript"/>
/// （多 Boss，内嵌 <see cref="EcsEncounterModule"/> 阶段）脚本，使用 <see cref="DutyEcsBuilder"/> 构建蓝图。
/// </summary>
internal static class BmrEcsScriptEmitter
{
    public static (string FileName, string SourceCode, int EmissionCount, List<string> TodoReasons) EmitDutyScript(
        string dutyKey,
        uint territoryId,
        uint cfcId,
        IReadOnlyList<BmrParsedModule> bosses)
    {
        var pascalKey = BmrScriptEmitter.ToPascalIdentifier(dutyKey);
        var scriptClassName = $"{pascalKey}EncounterScript";
        var fileName = $"{scriptClassName}.cs";
        var ns = $"AEAssist4.DutyScripts.{pascalKey}";

        var sb = new StringBuilder(4096);
        var todos = new List<string>();
        var totalEmissions = 0;

        sb.AppendLine("using System.Numerics;");
        sb.AppendLine("using AEAssist4.CombatRoutine.Contracts;");
        sb.AppendLine("using AEAssist4.Mechanics;");
        sb.AppendLine();
        sb.AppendLine($"namespace {ns};");
        sb.AppendLine();
        sb.AppendLine("/// <summary>");
        sb.AppendLine($"/// Generated ECS encounter script from BossModReborn CFC {cfcId} for duty '{EscapeString(dutyKey)}' (Territory {territoryId}).");
        sb.AppendLine("/// </summary>");

        if (bosses.Count == 1)
        {
            var b = bosses[0];
            var specialized = CollectSpecializedEmissions(b);
            var hasSpecialized = specialized.Count > 0;

            sb.AppendLine($"public sealed class {scriptClassName} : EcsEncounterModule");
            sb.AppendLine("{");
            sb.AppendLine($"    public const string Key = \"{EscapeString(dutyKey)}\";");
            sb.AppendLine($"    public const uint MapTerritoryId = {territoryId}u;");
            sb.AppendLine();
            sb.AppendLine("    public override string DutyKey => Key;");
            sb.AppendLine("    public override uint TerritoryId => MapTerritoryId;");
            sb.AppendLine();
            sb.AppendLine($"    public {scriptClassName}()");
            sb.AppendLine($"        : base({FormatArenaBounds(b.Arena)})");
            sb.AppendLine("    {");
            if (hasSpecialized)
                sb.AppendLine("        RegisterComponents();");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    protected override void BuildBlueprint(DutyEcsBuilder b)");
            sb.AppendLine("    {");
            totalEmissions += EmitBlueprintBody(sb, b, "        ", todos);
            sb.AppendLine("    }");

            if (hasSpecialized)
            {
                sb.AppendLine();
                sb.AppendLine("    protected override void OnInitializeComponents()");
                sb.AppendLine("    {");
                sb.AppendLine("        base.OnInitializeComponents();");
                sb.AppendLine("        RegisterComponents();");
                sb.AppendLine("    }");
                sb.AppendLine();
                sb.AppendLine("    private void RegisterComponents()");
                sb.AppendLine("    {");
                totalEmissions += EmitSpecializedList(sb, specialized, "        ");
                sb.AppendLine("    }");
            }

            sb.AppendLine("}");
        }
        else
        {
            sb.AppendLine($"public sealed class {scriptClassName} : MultiBossEncounterScript");
            sb.AppendLine("{");
            sb.AppendLine($"    public const string Key = \"{EscapeString(dutyKey)}\";");
            sb.AppendLine($"    public const uint MapTerritoryId = {territoryId}u;");
            sb.AppendLine();
            sb.AppendLine("    public override string DutyKey => Key;");
            sb.AppendLine("    public override uint TerritoryId => MapTerritoryId;");
            sb.AppendLine();
            sb.AppendLine($"    public {scriptClassName}()");
            sb.AppendLine("    {");

            var usedNames = new HashSet<string>(StringComparer.Ordinal);
            var stageNames = new List<string>(bosses.Count);
            for (var i = 0; i < bosses.Count; i++)
            {
                var baseName = BmrScriptEmitter.ToPascalIdentifier(bosses[i].ClassName) + "Module";
                var unique = baseName;
                var suffix = 2;
                while (!usedNames.Add(unique))
                    unique = $"{baseName}{suffix++}";
                stageNames.Add(unique);

                var oidLit = bosses[i].PrimaryActorOid != 0u ? $"0x{bosses[i].PrimaryActorOid:X}u" : string.Empty;
                sb.AppendLine($"        RegisterBoss(new {unique}(), [{oidLit}]);");
            }

            sb.AppendLine("    }");

            for (var i = 0; i < bosses.Count; i++)
            {
                var b = bosses[i];
                var stageName = stageNames[i];
                var specialized = CollectSpecializedEmissions(b);
                var hasSpecialized = specialized.Count > 0;

                sb.AppendLine();
                sb.AppendLine($"    private sealed class {stageName} : EcsEncounterModule");
                sb.AppendLine("    {");
                sb.AppendLine("        public override string DutyKey => Key;");
                sb.AppendLine("        public override uint TerritoryId => MapTerritoryId;");
                sb.AppendLine();
                sb.AppendLine($"        public {stageName}()");
                sb.AppendLine($"            : base({FormatArenaBounds(b.Arena)})");
                sb.AppendLine("        {");
                if (hasSpecialized)
                    sb.AppendLine("            RegisterComponents();");
                sb.AppendLine("        }");
                sb.AppendLine();
                sb.AppendLine("        protected override void BuildBlueprint(DutyEcsBuilder b)");
                sb.AppendLine("        {");
                totalEmissions += EmitBlueprintBody(sb, b, "            ", todos);
                sb.AppendLine("        }");

                if (hasSpecialized)
                {
                    sb.AppendLine();
                    sb.AppendLine("        protected override void OnInitializeComponents()");
                    sb.AppendLine("        {");
                    sb.AppendLine("            base.OnInitializeComponents();");
                    sb.AppendLine("            RegisterComponents();");
                    sb.AppendLine("        }");
                    sb.AppendLine();
                    sb.AppendLine("        private void RegisterComponents()");
                    sb.AppendLine("        {");
                    totalEmissions += EmitSpecializedList(sb, specialized, "            ");
                    sb.AppendLine("        }");
                }

                sb.AppendLine("    }");
            }

            sb.AppendLine("}");
        }

        return (fileName, sb.ToString(), totalEmissions, todos);
    }

    /// <summary>根据组件名、基类名与额外提示文本推断 StayMove 状态极性，避免盲标热病。</summary>
    internal static StatusFactPolarity InferStayMovePolarity(string? componentName, string? baseTypeName, string? stringParam)
    {
        var hint = $"{componentName} {baseTypeName} {stringParam}";
        if (hint.Contains("Freez", StringComparison.OrdinalIgnoreCase)
            || hint.Contains("KeepMov", StringComparison.OrdinalIgnoreCase)
            || hint.Contains("MustMov", StringComparison.OrdinalIgnoreCase)
            || (hint.Contains("Move", StringComparison.OrdinalIgnoreCase)
                && !hint.Contains("StayMove", StringComparison.OrdinalIgnoreCase)
                && !hint.Contains("NoMove", StringComparison.OrdinalIgnoreCase)
                && !hint.Contains("DoNotMove", StringComparison.OrdinalIgnoreCase)))
        {
            return StatusFactPolarity.Freezing;
        }

        if (hint.Contains("NoMove", StringComparison.OrdinalIgnoreCase)
            || hint.Contains("DoNotMove", StringComparison.OrdinalIgnoreCase)
            || hint.Contains("Accel", StringComparison.OrdinalIgnoreCase)
            || hint.Contains("Chain", StringComparison.OrdinalIgnoreCase)
            || hint.Contains("Stop", StringComparison.OrdinalIgnoreCase)
            || hint.Contains("Stay2", StringComparison.OrdinalIgnoreCase)
            || hint.Contains("Condemn", StringComparison.OrdinalIgnoreCase))
        {
            return StatusFactPolarity.NoMovement;
        }

        return StatusFactPolarity.Pyretic;
    }

    private static int EmitBlueprintBody(StringBuilder sb, BmrParsedModule boss, string indent, List<string> globalTodos)
    {
        var count = 0;
        var seenTodos = new HashSet<string>(StringComparer.Ordinal);
        void RecordCustomReason(string reason)
        {
            var sanitized = SanitizeAsciiComment(reason);
            if (!string.IsNullOrEmpty(sanitized) && seenTodos.Add(sanitized))
                globalTodos.Add(sanitized);
        }

        sb.AppendLine($"{indent}// Source: {SanitizeAsciiComment(boss.RelativePath)}");
        sb.AppendLine($"{indent}b.BaseArena({FormatArenaBounds(boss.Arena)});");

        if (boss.Arena.IsDynamic)
            RecordCustomReason($"{boss.ClassName}: dynamic Arena.Bounds changes");

        foreach (var r in boss.ModuleCustomReasons)
            RecordCustomReason(r);

        ushort nextTag = 10;
        var seenOids = new HashSet<uint>();
        if (boss.PrimaryActorOid != 0u && seenOids.Add(boss.PrimaryActorOid))
        {
            sb.AppendLine($"{indent}b.Oid(0x{boss.PrimaryActorOid:X}u, {nextTag++}, isBoss: true);");
            count++;
        }

        foreach (var addOid in boss.AdditionalBossOids)
        {
            if (addOid != 0u && seenOids.Add(addOid))
            {
                sb.AppendLine($"{indent}b.Oid(0x{addOid:X}u, {nextTag++}, isBoss: true);");
                count++;
            }
        }

        var seenAoes = new HashSet<uint>();
        var seenStatuses = new HashSet<uint>();
        var seenHintKeys = new HashSet<(string, uint, uint)>();
        var hints = new List<BmrHintEntry>();

        foreach (var comp in boss.Components)
        {
            foreach (var em in comp.Emissions)
            {
                switch (em.Kind)
                {
                    case "SimpleAoe":
                    {
                        var hazardShape = ParseHazardShapeLiteral(em.Shape);
                        var origin = em.Flag1 ? "AoeOriginSource.SourceActor" : "AoeOriginSource.CastLocation";
                        var isCharge = em.Flag1 ? "true" : "false";
                        foreach (var aid in em.ActionIds)
                        {
                            if (aid == 0u || !seenAoes.Add(aid))
                                continue;
                            sb.AppendLine($"{indent}b.SimpleAoe({aid}u, {hazardShape}, {F(em.Param1)}, {F(em.Param2)}, {F(em.Param3)}, {origin}, isCharge: {isCharge});");
                            count++;
                        }
                        break;
                    }
                    case "Cleave":
                    {
                        var hazardShape = em.Shape switch
                        {
                            "Rect" => "HazardShape.Rect",
                            "Circle" => "HazardShape.Circle",
                            _ => "HazardShape.Cone"
                        };
                        foreach (var aid in em.ActionIds)
                        {
                            if (aid == 0u || !seenAoes.Add(aid))
                                continue;
                            sb.AppendLine($"{indent}b.SimpleAoe({aid}u, {hazardShape}, {F(MathF.Max(1f, em.Param1))}, {F(em.Param2)}, 0f, AoeOriginSource.SourceActor, isCharge: false);");
                            count++;
                        }
                        break;
                    }
                    case "StayMove":
                    {
                        var polarity = InferStayMovePolarity(comp.ClassName, comp.BaseTypeName, em.StringParam);
                        foreach (var sid in em.StatusIds)
                        {
                            if (sid == 0u || !seenStatuses.Add(sid))
                                continue;
                            sb.AppendLine($"{indent}b.StayMoveStatus({sid}u, StatusFactPolarity.{polarity});");
                            count++;
                        }
                        break;
                    }
                    case "Hints":
                    {
                        foreach (var h in em.Hints)
                        {
                            if (seenHintKeys.Add((h.Kind, h.ActionId, h.StatusId)))
                                hints.Add(h);
                        }
                        break;
                    }
                }
            }
        }

        foreach (var h in hints)
        {
            sb.AppendLine($"{indent}b.CombatHint(CombatHintKind.{h.Kind}, actionId: {h.ActionId}u, statusId: {h.StatusId}u, severity: {h.Severity}, hintCode: \"{EscapeString(h.HintCode)}\");");
            count++;
        }

        return count;
    }

    private static List<(BmrEmission Emission, string BaseTypeName)> CollectSpecializedEmissions(BmrParsedModule boss)
    {
        var list = new List<(BmrEmission, string)>();
        foreach (var comp in boss.Components)
        {
            foreach (var em in comp.Emissions)
            {
                if (em.Kind is "SimpleAoe" or "Cleave" or "StayMove" or "Hints")
                    continue;
                list.Add((em, comp.BaseTypeName));
            }
        }
        return list;
    }

    private static int EmitSpecializedList(
        StringBuilder sb,
        List<(BmrEmission Emission, string BaseTypeName)> items,
        string indent)
    {
        var count = 0;
        for (var i = 0; i < items.Count; i++)
            count += BmrScriptEmitter.EmitSpecializedComponent(sb, items[i].Emission, indent, items[i].BaseTypeName);
        return count;
    }

    private static string ParseHazardShapeLiteral(string? shape) => shape switch
    {
        "Donut" => "HazardShape.Donut",
        "Cone" => "HazardShape.Cone",
        "Rect" => "HazardShape.Rect",
        "Cross" => "HazardShape.Cross",
        "DonutSector" => "HazardShape.DonutSector",
        "Capsule" => "HazardShape.Capsule",
        _ => "HazardShape.Circle"
    };

    private static string FormatArenaBounds(BmrArenaSpec arena)
    {
        if (!arena.ArenaResolved && !arena.IsSimpleBossModule)
            return "ArenaBoundsSpec.Unbounded()";

        var cx = F(arena.CenterXZ.X);
        var cz = F(arena.CenterXZ.Y);
        var center = $"new Vector2({cx}, {cz})";
        return arena.Kind switch
        {
            BmrArenaKind.Square => $"ArenaBoundsSpec.Rect({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))})",
            BmrArenaKind.Rect => $"ArenaBoundsSpec.Rect({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))}, {F(MathF.Max(1f, arena.HalfLength))}, {F(arena.RotationRad)})",
            BmrArenaKind.Unbounded => "ArenaBoundsSpec.Unbounded()",
            _ => $"ArenaBoundsSpec.Circle({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))})"
        };
    }

    private static string F(float value)
    {
        if (!float.IsFinite(value))
            return "0f";
        var rounded = MathF.Round(value, 3);
        if (MathF.Abs(rounded) < 1e-4f)
            return "0f";
        return rounded.ToString("0.###", CultureInfo.InvariantCulture) + "f";
    }

    private static string EscapeString(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string SanitizeAsciiComment(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (ch >= 32 && ch <= 126)
                sb.Append(ch);
            else if (ch is '\r' or '\n' or '\t')
                sb.Append(' ');
        }
        return sb.ToString().Trim();
    }
}
