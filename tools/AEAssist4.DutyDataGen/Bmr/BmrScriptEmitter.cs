using System.Globalization;
using System.Text;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// Emits clean, zero-alloc, ScriptSafetyPolicy-compliant, ASCII-only C# encounter scripts
/// from parsed <see cref="BmrParsedModule"/> definitions.
/// </summary>
internal static class BmrScriptEmitter
{
    public static (string FileName, string SourceCode, int EmissionCount, List<string> TodoReasons) EmitDutyScript(
        string dutyKey,
        uint territoryId,
        uint cfcId,
        IReadOnlyList<BmrParsedModule> bosses)
    {
        var pascalKey = ToPascalIdentifier(dutyKey);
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
        sb.AppendLine($"/// Generated from BossModReborn CFC {cfcId} for duty '{dutyKey}' (Territory {territoryId}).");
        sb.AppendLine("/// </summary>");

        if (bosses.Count == 1)
        {
            var b = bosses[0];
            sb.AppendLine($"public sealed class {scriptClassName} : EncounterModule, IEncounterScript");
            sb.AppendLine("{");
            sb.AppendLine($"    public const string Key = \"{EscapeString(dutyKey)}\";");
            sb.AppendLine($"    public const uint MapTerritoryId = {territoryId}u;");
            sb.AppendLine();
            sb.AppendLine("    public string DutyKey => Key;");
            sb.AppendLine("    public uint TerritoryId => MapTerritoryId;");
            sb.AppendLine();
            sb.AppendLine($"    public {scriptClassName}()");
            sb.AppendLine($"        : base({FormatArenaBounds(b.Arena)})");
            sb.AppendLine("    {");
            sb.AppendLine("        RegisterComponents();");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);");
            sb.AppendLine("    public new void ResetRun() => base.ResetRun();");
            sb.AppendLine("    protected override void OnInitializeComponents() => RegisterComponents();");
            sb.AppendLine();
            sb.AppendLine("    private void RegisterComponents()");
            sb.AppendLine("    {");
            totalEmissions += EmitBossBody(sb, b, "        ", todos);
            sb.AppendLine("    }");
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
                var baseName = ToPascalIdentifier(bosses[i].ClassName) + "Module";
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
                sb.AppendLine();
                sb.AppendLine($"    private sealed class {stageName} : EncounterModule");
                sb.AppendLine("    {");
                sb.AppendLine($"        public {stageName}()");
                sb.AppendLine($"            : base({FormatArenaBounds(b.Arena)})");
                sb.AppendLine("        {");
                sb.AppendLine("            RegisterComponents();");
                sb.AppendLine("        }");
                sb.AppendLine();
                sb.AppendLine("        protected override void OnInitializeComponents() => RegisterComponents();");
                sb.AppendLine();
                sb.AppendLine("        private void RegisterComponents()");
                sb.AppendLine("        {");
                totalEmissions += EmitBossBody(sb, b, "            ", todos);
                sb.AppendLine("        }");
                sb.AppendLine("    }");
            }

            sb.AppendLine("}");
        }

        return (fileName, sb.ToString(), totalEmissions, todos);
    }

    private static int EmitBossBody(StringBuilder sb, BmrParsedModule boss, string indent, List<string> globalTodos)
    {
        var count = 0;
        var seenTodos = new HashSet<string>(StringComparer.Ordinal);

        void EmitTodo(string reason)
        {
            var sanitized = SanitizeAsciiComment(reason);
            if (seenTodos.Add(sanitized))
            {
                sb.AppendLine($"{indent}// TODO(BMR-CUSTOM): {sanitized}");
                globalTodos.Add(sanitized);
            }
        }

        sb.AppendLine($"{indent}// Source: {SanitizeAsciiComment(boss.RelativePath)}");

        if (boss.Arena.IsDynamic)
            EmitTodo($"{boss.ClassName}: dynamic Arena.Bounds changes");

        foreach (var r in boss.ModuleCustomReasons)
            EmitTodo(r);

        var hints = new List<BmrHintEntry>();
        var seenHintKeys = new HashSet<(string, uint, uint)>();

        foreach (var comp in boss.Components)
        {
            foreach (var em in comp.Emissions)
            {
                if (em.Kind == "Hints")
                {
                    foreach (var h in em.Hints)
                    {
                        if (seenHintKeys.Add((h.Kind, h.ActionId, h.StatusId)))
                            hints.Add(h);
                    }
                    continue;
                }

                count += EmitSpecializedComponent(sb, em, indent, comp.BaseTypeName);
            }
        }

        if (hints.Count > 0)
        {
            sb.AppendLine($"{indent}ActivatePersistentComponent(new CombatHintsComponent(this, [");
            foreach (var h in hints)
            {
                sb.AppendLine($"{indent}    new CombatHintRule {{ Kind = CombatHintKind.{h.Kind}, ActionId = {h.ActionId}u, StatusId = {h.StatusId}u, Severity = {h.Severity}, HintCode = \"{EscapeString(h.HintCode)}\" }},");
            }
            sb.AppendLine($"{indent}]));");
            count += hints.Count;
        }

        return count;
    }

    internal static int EmitSpecializedComponent(StringBuilder sb, BmrEmission em, string indent, string? baseTypeName = null)
    {
        var emitted = 0;
        switch (em.Kind)
        {
            case "SimpleAoe":
            {
                var hazardShape = em.Shape switch
                {
                    "Donut" => "HazardShape.Donut",
                    "Cone" => "HazardShape.Cone",
                    "Rect" => "HazardShape.Rect",
                    "Cross" => "HazardShape.Cross",
                    "DonutSector" => "HazardShape.DonutSector",
                    "Capsule" => "HazardShape.Capsule",
                    _ => "HazardShape.Circle"
                };
                var origin = em.Flag1 ? "AoeOriginSource.SourceActor" : "AoeOriginSource.CastLocation";
                foreach (var aid in em.ActionIds)
                {
                    var isCharge = em.Flag1 ? "true" : "false";
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new SimpleAoeComponent(this, {aid}u, {hazardShape}, {F(em.Param1)}, {F(em.Param2)}, {F(em.Param3)}, {origin}, isChargeRect: {isCharge}));");
                    emitted++;
                }
                break;
            }
            case "LineOfSight":
            {
                var mode = em.Flag1 ? "LineOfSightMode.Rect" : "LineOfSightMode.Radial";
                var blockers = FormatUIntArray(em.DataIds);
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new LineOfSightAoeComponent(this, {aid}u, {F(em.Param1)}, {blockers}, mode: {mode}));");
                    emitted++;
                }
                break;
            }
            case "SpreadFromCast":
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new SpreadFromCastComponent(this, {aid}u, {F(em.Param1)}));");
                    emitted++;
                }
                break;
            case "SpreadFromIcon":
            {
                var clearAid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                foreach (var icon in em.IconIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new SpreadFromIconComponent(this, {icon}u, {F(em.Param1)}, durationSec: {F(MathF.Max(1f, em.DurationSec))}, clearActionId: {clearAid}u));");
                    emitted++;
                }
                break;
            }
            case "StackWithCast":
                foreach (var aid in em.ActionIds)
                {
                    var donut = em.Flag1 ? "true" : "false";
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new StackWithCastComponent(this, {aid}u, {F(em.Param1)}, isDonutStack: {donut}, donutInnerRadiusYalms: {F(em.Param2)}));");
                    emitted++;
                }
                break;
            case "StackWithIcon":
            {
                var resolveAid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                foreach (var icon in em.IconIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new StackWithIconComponent(this, {icon}u, {resolveAid}u, {F(em.Param1)}, durationSec: {F(MathF.Max(1f, em.DurationSec))}));");
                    emitted++;
                }
                break;
            }
            case "LineStack":
            {
                var icon = em.IconIds.Length > 0 ? em.IconIds[0] : 0u;
                var aid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                var castAid = em.SecondaryActionIds.Length > 0 ? em.SecondaryActionIds[0] : 0u;
                sb.AppendLine($"{indent}ActivatePersistentComponent(new LineStackComponent(this, {icon}u, {aid}u, lengthYalms: {F(MathF.Max(5f, em.Param1))}, halfWidthYalms: {F(MathF.Max(0.5f, em.Param2))}, durationSec: {F(MathF.Max(1f, em.DurationSec))}, castActionId: {castAid}u));");
                emitted++;
                break;
            }
            case "BaitAway":
            {
                var hazardShape = em.Shape switch
                {
                    "Cone" => "HazardShape.Cone",
                    "Rect" => "HazardShape.Rect",
                    "Cross" => "HazardShape.Cross",
                    _ => "HazardShape.Circle"
                };
                var aid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                var icon = em.IconIds.Length > 0 ? em.IconIds[0] : 0u;
                var tether = em.TetherIds.Length > 0 ? em.TetherIds[0] : 0u;
                var tb = em.Flag1 ? "true" : "false";
                sb.AppendLine($"{indent}ActivatePersistentComponent(new BaitAwayComponent(this, {hazardShape}, {F(MathF.Max(0.5f, em.Param1))}, {F(em.Param2)}, actionId: {aid}u, iconId: {icon}u, tetherId: {tether}u, isTankBuster: {tb}));");
                emitted++;
                break;
            }
            case "SharedTankbuster":
            {
                var aid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                var icon = em.IconIds.Length > 0 ? em.IconIds[0] : 0u;
                sb.AppendLine($"{indent}ActivatePersistentComponent(new SharedTankbusterComponent(this, {F(MathF.Max(1f, em.Param1))}, actionId: {aid}u, iconId: {icon}u));");
                emitted++;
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
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new CleaveComponent(this, {aid}u, {hazardShape}, {F(MathF.Max(1f, em.Param1))}, {F(em.Param2)}));");
                    emitted++;
                }
                break;
            }
            case "Knockback":
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new KnockbackComponent(this, {aid}u, {F(MathF.Max(0.5f, em.Param1))}, isRadial: {(em.Flag1 ? "true" : "false")}, ignoreImmunity: {(em.Flag2 ? "true" : "false")}, isDrawIn: {(em.Flag3 ? "true" : "false")}));");
                    emitted++;
                }
                break;
            case "Gaze":
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new Gaze(this, {aid}u, invertLookAt: {(em.Flag1 ? "true" : "false")}));");
                    emitted++;
                }
                break;
            case "Tower":
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new TowerComponent(this, {aid}u, defaultRadiusYalms: {F(MathF.Max(1f, em.Param1))}, defaultMinSoakers: {em.IntParam1}, defaultMaxSoakers: {em.IntParam2}));");
                    emitted++;
                }
                break;
            case "Twister":
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new TwisterComponent(this, {aid}u, radiusYalms: {F(MathF.Max(0.5f, em.Param1))}));");
                    emitted++;
                }
                break;
            case "Voidzone":
            {
                var oid = em.DataIds.Length > 0 ? em.DataIds[0] : 0u;
                var aid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                sb.AppendLine($"{indent}ActivatePersistentComponent(new VoidzoneComponent(this, {F(MathF.Max(0.5f, em.Param1))}, entityDataId: {oid}u, dropActionId: {aid}u));");
                emitted++;
                break;
            }
            case "Adds":
                sb.AppendLine($"{indent}ActivatePersistentComponent(new AddsPriorityComponent(this, {FormatUIntArray(em.DataIds)}, priority: {em.IntParam1}));");
                emitted++;
                break;
            case "Tether":
            {
                var kind = em.StringParam switch
                {
                    "Chains" => "TetherMechanicKind.Chains",
                    "StretchTether" => "TetherMechanicKind.StretchTether",
                    _ => "TetherMechanicKind.InterceptTether"
                };
                foreach (var tid in em.TetherIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new TetherComponent(this, {tid}u, {kind}, distanceYalms: {F(MathF.Max(2f, em.Param1))}));");
                    emitted++;
                }
                break;
            }
            case "StayMove":
            {
                var sid = em.StatusIds.Length > 0 ? em.StatusIds[0] : 0u;
                var polarity = BmrEcsScriptEmitter.InferStayMovePolarity(em.SourceComponent, baseTypeName, em.StringParam);
                var argName = polarity switch
                {
                    StatusFactPolarity.Freezing => "freezingStatusId",
                    StatusFactPolarity.NoMovement => "noMovementStatusId",
                    _ => "pyreticStatusId"
                };
                sb.AppendLine($"{indent}ActivatePersistentComponent(new StayMoveComponent(this, {argName}: {sid}u));");
                emitted++;
                break;
            }
            case "ForcedMarch":
            {
                var s = em.StatusIds;
                sb.AppendLine($"{indent}ActivatePersistentComponent(new ForcedMarchComponent(this, {s[0]}u, backwardStatusId: {(s.Length > 1 ? s[1] : 0u)}u, leftStatusId: {(s.Length > 2 ? s[2] : 0u)}u, rightStatusId: {(s.Length > 3 ? s[3] : 0u)}u, marchDistanceYalms: {F(MathF.Max(4f, em.Param1))}));");
                emitted++;
                break;
            }
            case "ThinIce":
                sb.AppendLine($"{indent}ActivatePersistentComponent(new ThinIceComponent(this, {em.StatusIds[0]}u, slideDistanceYalms: {F(MathF.Max(1f, em.Param1))}));");
                emitted++;
                break;
            case "Misdirection":
                sb.AppendLine($"{indent}ActivatePersistentComponent(new MisdirectionComponent(this, {em.StatusIds[0]}u));");
                emitted++;
                break;
            case "DirectionalParry":
                sb.AppendLine($"{indent}ActivatePersistentComponent(new DirectionalParryComponent(this, {em.StatusIds[0]}u));");
                emitted++;
                break;
        }
        return emitted;
    }

    private static string FormatArenaBounds(BmrArenaSpec arena)
    {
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

    private static string FormatUIntArray(uint[] values)
    {
        if (values.Length == 0)
            return "[]";
        var sb = new StringBuilder();
        sb.Append('[');
        for (var i = 0; i < values.Length; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append($"0x{values[i]:X}u");
        }
        sb.Append(']');
        return sb.ToString();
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

    internal static string ToPascalIdentifier(string raw)
    {
        var sb = new StringBuilder(raw.Length + 4);
        var capNext = true;
        foreach (var ch in raw)
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                if (sb.Length == 0 && char.IsAsciiDigit(ch))
                    sb.Append('D');
                sb.Append(capNext ? char.ToUpperInvariant(ch) : ch);
                capNext = false;
            }
            else
            {
                capNext = true;
            }
        }
        return sb.Length > 0 ? sb.ToString() : "Duty";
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
