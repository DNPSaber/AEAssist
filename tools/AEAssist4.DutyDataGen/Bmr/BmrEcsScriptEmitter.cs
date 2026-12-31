using System.Globalization;
using System.Numerics;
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

    private static bool RequiresSpecializedSimpleAoe(BmrEmission em) =>
        em.MaxCasts > 0
        || em.RiskyWithSecondsLeft > 0f
        || MathF.Abs(em.DirectionOffsetRad) > 1e-4f
        || em.Inverted
        || em.Shape is "TriCone" or "ArcCapsule";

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

        if (boss.Arena.IsDynamic && boss.Arena.MapEffectArenaRules.Count == 0)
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

        // Dynamic arena transitions extracted from OnMapEffect switch cases.
        if (boss.Arena.MapEffectArenaRules.Count > 0)
        {
            ushort nextModId = 1;
            var seenMapEffects = new HashSet<(byte, uint)>();
            foreach (var rule in boss.Arena.MapEffectArenaRules)
            {
                if (!seenMapEffects.Add((rule.Index, rule.State)))
                    continue;
                if (!rule.HasBounds && !rule.HasCenter)
                    continue;

                var targetBounds = rule.HasBounds ? rule.Bounds : CloneArenaWithCenter(boss.Arena, rule.CenterXZ);
                if (rule.HasBounds && rule.HasCenter)
                {
                    targetBounds.CenterXZ = rule.CenterXZ;
                    targetBounds.CenterResolved = true;
                }
                else if (rule.HasBounds && !targetBounds.CenterResolved)
                {
                    targetBounds.CenterXZ = boss.Arena.CenterXZ;
                    targetBounds.CenterResolved = boss.Arena.CenterResolved;
                }

                var tag = nextTag++;
                var modId = nextModId++;
                sb.AppendLine($"{indent}b.MapEffect({rule.Index}, 0x{rule.State:X}u, {tag});");
                sb.AppendLine($"{indent}b.On(MechEventKind.MapEffect, {tag}).SetArenaModifier({modId}, 10, ArenaModifierOp.ReplaceOuter, {FormatArenaBounds(targetBounds)});");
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
                        if (RequiresSpecializedSimpleAoe(em))
                            continue;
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
                    case "StayMove":
                    {
                        foreach (var pair in em.StayMovePairs)
                        {
                            if (pair.StatusId == 0u || pair.Role == StayMoveRole.Unknown || !seenStatuses.Add(pair.StatusId))
                                continue;
                            var polarity = pair.Role switch
                            {
                                StayMoveRole.Freezing => "Freezing",
                                StayMoveRole.NoMovement => "NoMovement",
                                _ => "Pyretic"
                            };
                            sb.AppendLine($"{indent}b.StayMoveStatus({pair.StatusId}u, StatusFactPolarity.{polarity});");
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

    private static BmrArenaSpec CloneArenaWithCenter(BmrArenaSpec src, Vector2 center)
    {
        var copy = new BmrArenaSpec
        {
            Kind = src.Kind,
            CenterXZ = center,
            HalfWidthOrRadius = src.HalfWidthOrRadius,
            HalfLength = src.HalfLength,
            RotationRad = src.RotationRad,
            ArenaResolved = src.ArenaResolved,
            CenterResolved = true,
            IsSimpleBossModule = src.IsSimpleBossModule
        };
        copy.Cutouts.AddRange(src.Cutouts);
        copy.OuterVertices.AddRange(src.OuterVertices);
        foreach (var p in src.OuterParts) copy.OuterParts.Add([.. p]);
        foreach (var h in src.HolePolygons) copy.HolePolygons.Add([.. h]);
        return copy;
    }

    private static List<(BmrEmission Emission, string BaseTypeName)> CollectSpecializedEmissions(BmrParsedModule boss)
    {
        var list = new List<(BmrEmission, string)>();
        foreach (var comp in boss.Components)
        {
            foreach (var em in comp.Emissions)
            {
                if (em.Kind is "StayMove" or "Hints")
                    continue;
                if (em.Kind == "SimpleAoe" && !RequiresSpecializedSimpleAoe(em))
                    continue;
                // Cleave now always emits CleaveComponent (never static b.SimpleAoe).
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

    internal static string ParseHazardShapeLiteral(string? shape) => shape switch
    {
        "Donut" => "HazardShape.Donut",
        "Cone" => "HazardShape.Cone",
        "Rect" => "HazardShape.Rect",
        "Cross" => "HazardShape.Cross",
        "DonutSector" => "HazardShape.DonutSector",
        "Capsule" => "HazardShape.Capsule",
        "ArcCapsule" => "HazardShape.ArcCapsule",
        "TriCone" => "HazardShape.Polygon",
        _ => "HazardShape.Circle"
    };

    internal static string FormatArenaBounds(BmrArenaSpec arena)
    {
        if (!arena.ArenaResolved && !arena.IsSimpleBossModule)
            return "ArenaBoundsSpec.Unbounded()";

        var cx = F(arena.CenterXZ.X);
        var cz = F(arena.CenterXZ.Y);
        var center = $"new Vector2({cx}, {cz})";

        if (arena.Kind == BmrArenaKind.Unbounded)
            return "ArenaBoundsSpec.Unbounded()";

        if (arena.Kind == BmrArenaKind.Custom)
        {
            // Single convex polygon with 3..8 vertices and no holes/cutouts -> ConvexPolygon.
            if (arena.OuterParts.Count <= 1
                && arena.HolePolygons.Count == 0
                && arena.Cutouts.Count == 0
                && arena.OuterVertices.Count is >= 3 and <= 8
                && BmrAstParser.IsConvexPolygon(arena.OuterVertices))
            {
                return $"ArenaBoundsSpec.ConvexPolygon([{FormatVector2List(arena.OuterVertices)}])";
            }

            // Multi-part outer, polygon holes, >8 vertices, or concave outer -> ComplexPolygonArena.
            if (arena.OuterParts.Count > 1
                || arena.HolePolygons.Count > 0
                || arena.OuterVertices.Count > 8
                || (arena.OuterVertices.Count >= 3 && !BmrAstParser.IsConvexPolygon(arena.OuterVertices)))
            {
                var outers = arena.OuterParts.Count > 0
                    ? arena.OuterParts
                    : [BuildFallbackRectRing(arena.CenterXZ, MathF.Max(1f, arena.HalfWidthOrRadius), MathF.Max(1f, arena.HalfLength), arena.RotationRad)];
                var outerLit = string.Join(", ", outers.Where(p => p.Count >= 3).Select(p => $"new Vector2[] {{ {FormatVector2List(p)} }}"));
                if (string.IsNullOrEmpty(outerLit))
                    return $"ArenaBoundsSpec.Rect({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))}, {F(MathF.Max(1f, arena.HalfLength))}, {F(arena.RotationRad)})";

                if (arena.HolePolygons.Count > 0)
                {
                    var holeLit = string.Join(", ", arena.HolePolygons.Where(h => h.Count >= 3).Select(h => $"new Vector2[] {{ {FormatVector2List(h)} }}"));
                    return $"ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([{outerLit}], [{holeLit}]))";
                }
                return $"ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([{outerLit}]))";
            }
        }

        // Any bounded outer Circle/Square/Rect/Custom with cutouts -> CustomDiff (single unrotated) or CustomMultiDiff (multi or rotated).
        if (arena.Cutouts.Count > 0)
        {
            var outerHalfLenVal = arena.Kind switch
            {
                BmrArenaKind.Circle => 0f,
                BmrArenaKind.Square => MathF.Max(1f, arena.HalfWidthOrRadius),
                _ => MathF.Max(0f, arena.HalfLength)
            };

            if (arena.Cutouts.Count == 1
                && MathF.Abs(arena.Cutouts[0].RotationRad) <= 1e-4f
                && MathF.Abs(arena.RotationRad) <= 1e-4f)
            {
                var c = arena.Cutouts[0];
                var cCenter = $"new Vector2({F(c.CenterXZ.X)}, {F(c.CenterXZ.Y)})";
                var cHalfLen = c.IsRect ? F(MathF.Max(0.25f, c.Param2)) : "0f";
                return $"ArenaBoundsSpec.CustomDiff({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))}, {F(outerHalfLenVal)}, {cCenter}, {F(MathF.Max(0.25f, c.Param1))}, {cHalfLen})";
            }

            var cap = Math.Min(arena.Cutouts.Count, 16);
            var items = new string[cap];
            for (var i = 0; i < cap; i++)
            {
                var c = arena.Cutouts[i];
                var cCenter = $"new Vector2({F(c.CenterXZ.X)}, {F(c.CenterXZ.Y)})";
                items[i] = c.IsRect
                    ? $"ArenaCutout.Rect({cCenter}, {F(MathF.Max(0.25f, c.Param1))}, {F(MathF.Max(0.25f, c.Param2))}, {F(c.RotationRad)})"
                    : $"ArenaCutout.Circle({cCenter}, {F(MathF.Max(0.25f, c.Param1))})";
            }
            return $"ArenaBoundsSpec.CustomMultiDiff({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))}, {F(outerHalfLenVal)}, [{string.Join(", ", items)}], {F(arena.RotationRad)})";
        }

        switch (arena.Kind)
        {
            case BmrArenaKind.Square:
            {
                var hw = F(MathF.Max(1f, arena.HalfWidthOrRadius));
                return MathF.Abs(arena.RotationRad) > 1e-4f
                    ? $"ArenaBoundsSpec.Rect({center}, {hw}, {hw}, {F(arena.RotationRad)})"
                    : $"ArenaBoundsSpec.Rect({center}, {hw}, {hw})";
            }
            case BmrArenaKind.Rect:
                return $"ArenaBoundsSpec.Rect({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))}, {F(MathF.Max(1f, arena.HalfLength))}, {F(arena.RotationRad)})";
            case BmrArenaKind.Custom:
                // Fallback for unresolved custom arenas: Rect bounding box (NOT Circle!).
                return $"ArenaBoundsSpec.Rect({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))}, {F(MathF.Max(1f, arena.HalfLength))}, {F(arena.RotationRad)})";
            default:
                return $"ArenaBoundsSpec.Circle({center}, {F(MathF.Max(1f, arena.HalfWidthOrRadius))})";
        }
    }

    private static List<Vector2> BuildFallbackRectRing(Vector2 center, float hw, float hl, float rotRad)
    {
        var sin = MathF.Sin(rotRad);
        var cos = MathF.Cos(rotRad);
        var fwd = new Vector2(sin, cos) * hl;
        var right = new Vector2(cos, -sin) * hw;
        return [center - fwd - right, center + fwd - right, center + fwd + right, center - fwd + right];
    }

    private static string FormatVector2List(IReadOnlyList<Vector2> verts) =>
        string.Join(", ", verts.Select(v => $"new Vector2({F(v.X)}, {F(v.Y)})"));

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
