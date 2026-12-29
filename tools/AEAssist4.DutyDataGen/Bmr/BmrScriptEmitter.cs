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
                var hazardShape = BmrEcsScriptEmitter.ParseHazardShapeLiteral(em.Shape);
                var origin = em.Flag1 ? "AoeOriginSource.SourceActor" : "AoeOriginSource.CastLocation";
                var extra = new StringBuilder();
                if (MathF.Abs(em.DirectionOffsetRad) > 1e-4f)
                    extra.Append($", facingOffsetRad: {F(em.DirectionOffsetRad)}");
                if (em.MaxCasts > 0)
                    extra.Append($", maxCasts: {em.MaxCasts}");
                if (em.RiskyWithSecondsLeft > 0f)
                    extra.Append($", riskyWithSecondsLeft: {F(em.RiskyWithSecondsLeft)}");
                foreach (var aid in em.ActionIds)
                {
                    var isCharge = em.Flag1 ? "true" : "false";
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new SimpleAoeComponent(this, {aid}u, {hazardShape}, {F(em.Param1)}, {F(em.Param2)}, {F(em.Param3)}, {origin}, isChargeRect: {isCharge}{extra}));");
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
                var icon = em.IconIds.Length > 0 ? em.IconIds[0] : 0u;
                var tether = em.TetherIds.Length > 0 ? em.TetherIds[0] : 0u;
                var tb = em.Flag1 ? "true" : "false";
                var centerAtTarget = em.Flag2 ? ", centerAtTarget: true" : string.Empty;
                var iconIdsArg = em.IconIds.Length > 1 ? $", iconIds: {FormatUIntArray(em.IconIds)}" : string.Empty;
                if (em.ActionIds.Length > 1)
                {
                    foreach (var aid in em.ActionIds)
                    {
                        sb.AppendLine($"{indent}ActivatePersistentComponent(new BaitAwayComponent(this, {hazardShape}, {F(MathF.Max(0.5f, em.Param1))}, {F(em.Param2)}, actionId: {aid}u, iconId: {icon}u, tetherId: {tether}u, isTankBuster: {tb}{centerAtTarget}{iconIdsArg}));");
                        emitted++;
                    }
                }
                else
                {
                    var aid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new BaitAwayComponent(this, {hazardShape}, {F(MathF.Max(0.5f, em.Param1))}, {F(em.Param2)}, actionId: {aid}u, iconId: {icon}u, tetherId: {tether}u, isTankBuster: {tb}{centerAtTarget}{iconIdsArg}));");
                    emitted++;
                }
                break;
            }
            case "Exaflare":
            {
                var hazardShape = BmrEcsScriptEmitter.ParseHazardShapeLiteral(em.Shape);
                var firstAid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                var restAid = em.SecondaryActionIds.Length > 0 ? em.SecondaryActionIds[0] : firstAid;
                var adv = em.Flag1 ? "true" : "false";
                sb.AppendLine($"{indent}ActivatePersistentComponent(new ExaflareComponent(this, {firstAid}u, {restAid}u, {F(MathF.Max(0.5f, em.Param1))}, {F(MathF.Max(0.5f, em.DelaySec))}, {F(MathF.Max(0.2f, em.IntervalSec))}, totalExplosions: {Math.Clamp(em.NumHits, 1, 12)}, advanceOnCastFinished: {adv}, shape: {hazardShape}, param2: {F(em.Param2)}, param3: {F(em.Param3)}));");
                emitted++;
                break;
            }
            case "ChasingAoe":
            {
                var hazardShape = BmrEcsScriptEmitter.ParseHazardShapeLiteral(em.Shape);
                var firstAid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                var restAid = em.SecondaryActionIds.Length > 0 ? em.SecondaryActionIds[0] : firstAid;
                var icon = em.IconIds.Length > 0 ? em.IconIds[0] : 0u;
                var tether = em.TetherIds.Length > 0 ? em.TetherIds[0] : 0u;
                sb.AppendLine($"{indent}ActivatePersistentComponent(new ChasingAoeComponent(this, {firstAid}u, {restAid}u, {F(MathF.Max(0.5f, em.Param1))}, intervalSec: {F(MathF.Max(0.2f, em.IntervalSec))}, numHits: {Math.Clamp(em.NumHits, 1, 16)}, iconId: {icon}u, tetherId: {tether}u, initialDelaySec: {F(em.DelaySec)}, moveDistanceYalms: {F(em.MinDistance)}, shape: {hazardShape}, param2: {F(em.Param2)}));");
                emitted++;
                break;
            }
            case "StackTogether":
            {
                var icon = em.IconIds.Length > 0 ? em.IconIds[0] : 0u;
                var status = em.StatusIds.Length > 0 ? em.StatusIds[0] : 0u;
                var resolveAid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                sb.AppendLine($"{indent}ActivatePersistentComponent(new StackTogetherComponent(this, {icon}u, statusId: {status}u, radiusYalms: {F(MathF.Max(1f, em.Param1))}, durationSec: {F(MathF.Max(0.5f, em.DurationSec))}, resolveActionId: {resolveAid}u));");
                emitted++;
                break;
            }
            case "StrictStackSpread":
            {
                var aid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                sb.AppendLine($"{indent}ActivatePersistentComponent(new StrictStackSpreadComponent(this, triggerActionId: {aid}u, goalRadiusYalms: {F(MathF.Max(0.5f, em.Param1))}, defaultDurationSec: {F(MathF.Max(0.5f, em.DurationSec))}));");
                emitted++;
                break;
            }
            case "WildCharge":
            {
                var aid = em.ActionIds.Length > 0 ? em.ActionIds[0] : 0u;
                var icon = em.IconIds.Length > 0 ? em.IconIds[0] : 0u;
                if (em.WildChargeRoles.Length > 0)
                {
                    var varName = $"wc_{aid}";
                    sb.AppendLine($"{indent}var {varName} = new WildChargeComponent(this, {aid}u, {F(MathF.Max(1f, em.Param1))}, lengthYalms: {F(MathF.Max(5f, em.Param2))}, iconId: {icon}u);");
                    foreach (var (slot, role) in em.WildChargeRoles)
                        sb.AppendLine($"{indent}{varName}.SetPlayerRole({slot}, WildChargePlayerRole.{role});");
                    sb.AppendLine($"{indent}ActivatePersistentComponent({varName});");
                }
                else
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new WildChargeComponent(this, {aid}u, {F(MathF.Max(1f, em.Param1))}, lengthYalms: {F(MathF.Max(5f, em.Param2))}, iconId: {icon}u));");
                }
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
                var oidsArg = em.DataIds.Length > 0 ? $", enemyOids: {FormatUIntArray(em.DataIds)}" : string.Empty;
                var originTargetArg = em.OriginAtTarget ? ", originAtTarget: true" : ", originAtTarget: false";
                var activeWhileCastingArg = em.Flag1 ? string.Empty : ", activeWhileCasting: false";
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new CleaveComponent(this, {aid}u, {hazardShape}, {F(MathF.Max(1f, em.Param1))}, {F(em.Param2)}, activeOnlyDuringCast: false{oidsArg}{originTargetArg}{activeWhileCastingArg}));");
                    emitted++;
                }
                break;
            }
            case "Knockback":
            {
                var extra = new StringBuilder();
                if (em.StopAtWall) extra.Append(", stopAtWall: true");
                if (em.StopAfterWall) extra.Append(", stopAfterWall: true");
                if (em.MinDistance > 0f) extra.Append($", minDistanceYalms: {F(em.MinDistance)}");
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new KnockbackComponent(this, {aid}u, {F(MathF.Max(0.5f, em.Param1))}, isRadial: {(em.Flag1 ? "true" : "false")}, ignoreImmunity: {(em.Flag2 ? "true" : "false")}, isDrawIn: {(em.Flag3 ? "true" : "false")}{extra}));");
                    emitted++;
                }
                break;
            }
            case "Gaze":
            {
                var fwdArg = MathF.Abs(em.ForwardOffsetRad) > 1e-4f ? $", forwardOffsetRad: {F(em.ForwardOffsetRad)}" : string.Empty;
                foreach (var aid in em.ActionIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new Gaze(this, {aid}u, invertLookAt: {(em.Flag1 ? "true" : "false")}{fwdArg}));");
                    emitted++;
                }
                break;
            }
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
                var extra = new StringBuilder();
                if (em.MoveHintLength > 0f) extra.Append($", moveHintLength: {F(em.MoveHintLength)}");
                if (em.Inverted) extra.Append(", inverted: true");
                if (em.DataIds.Length > 1) extra.Append($", entityDataIds: {FormatUIntArray(em.DataIds)}");
                if (em.ActionIds.Length > 1) extra.Append($", dropActionIds: {FormatUIntArray(em.ActionIds)}");
                sb.AppendLine($"{indent}ActivatePersistentComponent(new VoidzoneComponent(this, {F(MathF.Max(0.5f, em.Param1))}, entityDataId: {oid}u, dropActionId: {aid}u{extra}));");
                emitted++;
                break;
            }
            case "Adds":
            {
                var kindArg = em.Flag1 ? ", kind: PriorityTargetKind.Forbidden, reasonCode: \"pointless_add\"" : string.Empty;
                sb.AppendLine($"{indent}ActivatePersistentComponent(new AddsPriorityComponent(this, {FormatUIntArray(em.DataIds)}, priority: {em.IntParam1}{kindArg}));");
                emitted++;
                break;
            }
            case "Tether":
            {
                var kind = em.StringParam switch
                {
                    "Chains" => "TetherMechanicKind.Chains",
                    "StretchTether" => "TetherMechanicKind.StretchTether",
                    _ => "TetherMechanicKind.InterceptTether"
                };
                var spreadArg = !em.SpreadChains ? ", spreadChains: false" : string.Empty;
                foreach (var tid in em.TetherIds)
                {
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new TetherComponent(this, {tid}u, {kind}, distanceYalms: {F(MathF.Max(2f, em.Param1))}{spreadArg}));");
                    emitted++;
                }
                break;
            }
            case "StayMove":
            {
                foreach (var pair in em.StayMovePairs)
                {
                    if (pair.StatusId == 0u || pair.Role == StayMoveRole.Unknown)
                        continue;
                    var argName = pair.Role switch
                    {
                        StayMoveRole.Freezing => "freezingStatusId",
                        StayMoveRole.NoMovement => "noMovementStatusId",
                        _ => "pyreticStatusId"
                    };
                    sb.AppendLine($"{indent}ActivatePersistentComponent(new StayMoveComponent(this, {argName}: {pair.StatusId}u));");
                    emitted++;
                }
                break;
            }
            case "ForcedMarch":
            {
                var s = em.StatusIds;
                var extra = new StringBuilder();
                if (em.StopAtWall) extra.Append(", stopAtWall: true");
                if (em.StopAfterWall) extra.Append(", stopAfterWall: true");
                sb.AppendLine($"{indent}ActivatePersistentComponent(new ForcedMarchComponent(this, {s[0]}u, backwardStatusId: {(s.Length > 1 ? s[1] : 0u)}u, leftStatusId: {(s.Length > 2 ? s[2] : 0u)}u, rightStatusId: {(s.Length > 3 ? s[3] : 0u)}u, marchDistanceYalms: {F(MathF.Max(4f, em.Param1))}{extra}));");
                emitted++;
                break;
            }
            case "ThinIce":
            {
                var extra = new StringBuilder();
                if (em.StopAtWall) extra.Append(", stopAtWall: true");
                if (em.Flag1) extra.Append(", createForbiddenZones: true");
                sb.AppendLine($"{indent}ActivatePersistentComponent(new ThinIceComponent(this, {em.StatusIds[0]}u, slideDistanceYalms: {F(MathF.Max(1f, em.Param1))}{extra}));");
                emitted++;
                break;
            }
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

    private static string FormatArenaBounds(BmrArenaSpec arena) => BmrEcsScriptEmitter.FormatArenaBounds(arena);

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
