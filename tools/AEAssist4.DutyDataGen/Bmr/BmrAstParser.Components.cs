using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>BmrAstParser 组件解析与基础组件映射分部类。</summary>
internal sealed partial class BmrAstParser
{
    private const uint DefaultDirectionalParrySid = 680u;
    private const uint DefaultThinIceSid = 911u;

    /// <summary>
    /// 沿着中间抽象 BossComponent 基类链解析到最内层的 BMR 已知基类（如 <c>Components.SimpleAOEs</c>），
    /// 并收集派生类向基类构造函数传递的参数绑定映射（支持 <c>C011NSilkie.NFizzlingDuster</c> 等模式）。
    /// </summary>
    internal static (string BaseTypeName, ArgumentListSyntax? BaseArgs, Dictionary<string, ExpressionSyntax> ParamBindings) ResolveComponentBase(
        ClassDeclarationSyntax cls,
        NamespaceIndex index)
    {
        var bindings = new Dictionary<string, ExpressionSyntax>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        ClassDeclarationSyntax? cur = cls;
        string lastBaseName = string.Empty;
        ArgumentListSyntax? lastArgs = null;

        while (cur is not null && visited.Add(cur.Identifier.ValueText))
        {
            var baseType = cur.BaseList?.Types.FirstOrDefault();
            if (baseType is null)
                break;

            var rawBaseName = StripGenericArgs(LastSegment(baseType.Type.ToString()));
            ArgumentListSyntax? baseArgs = baseType is PrimaryConstructorBaseTypeSyntax pbt
                ? pbt.ArgumentList
                : cur.Members.OfType<ConstructorDeclarationSyntax>()
                    .FirstOrDefault(c => c.Initializer?.IsKind(SyntaxKind.BaseConstructorInitializer) == true)
                    ?.Initializer?.ArgumentList;

            lastBaseName = rawBaseName;
            lastArgs = baseArgs;

            if (rawBaseName is "BossComponent" or "CastCounter" or "CastCounterMulti" or "GenericAOEs"
                or "GenericKnockback" or "GenericTowers" or "GenericBaitAway" or "GenericLineOfSightAOE"
                or "UniformStackSpread" or "GenericStackSpread" or "GenericGaze" or "GenericRotatingAOE"
                or "GenericChasingAOEs" or "GenericTwister" or "GenericWildCharge" or "InverseWildCharge"
                or "GenericInvincible" or "GenericProtean" or "GenericForcedMarch" or "GenericSharedTankbuster"
                or "GenericBaitStack" or "GenericBaitProximity")
            {
                break;
            }

            if (IsKnownDirectBmrComponent(rawBaseName))
                break;

            // Only follow base class if it is declared inside the indexed BMR module scope.
            if (!index.Classes.TryGetValue(rawBaseName, out var baseCls) || baseArgs is null)
                break;

            var baseParams = GetConstructorParameters(baseCls);
            if (baseParams is not null)
            {
                var nextBindings = new Dictionary<string, ExpressionSyntax>(bindings, StringComparer.Ordinal);
                for (var i = 0; i < baseArgs.Arguments.Count && i < baseParams.Value.Count; i++)
                {
                    var arg = baseArgs.Arguments[i];
                    var paramName = arg.NameColon is not null
                        ? arg.NameColon.Name.Identifier.ValueText
                        : baseParams.Value[i].Identifier.ValueText;
                    var substituted = SubstituteParam(arg.Expression, bindings) ?? arg.Expression;
                    nextBindings[paramName] = substituted;
                }
                bindings = nextBindings;
            }

            cur = baseCls;
        }

        return (lastBaseName, lastArgs, bindings);
    }

    private static SeparatedSyntaxList<ParameterSyntax>? GetConstructorParameters(ClassDeclarationSyntax cls)
    {
        if (cls.ParameterList is not null)
            return cls.ParameterList.Parameters;
        var ctor = cls.Members.OfType<ConstructorDeclarationSyntax>().FirstOrDefault();
        return ctor?.ParameterList.Parameters;
    }

    internal static ExpressionSyntax? SubstituteParam(
        ExpressionSyntax? expr,
        IReadOnlyDictionary<string, ExpressionSyntax>? bindings)
    {
        if (expr is null || bindings is null || bindings.Count == 0)
            return expr;
        if (expr is IdentifierNameSyntax id && bindings.TryGetValue(id.Identifier.ValueText, out var bound))
            return bound;
        if (expr is ParenthesizedExpressionSyntax par)
        {
            var inner = SubstituteParam(par.Expression, bindings);
            if (ReferenceEquals(inner, par.Expression))
                return expr;
            return inner;
        }
        if (expr is CastExpressionSyntax cast)
        {
            var inner = SubstituteParam(cast.Expression, bindings);
            if (inner is not null && !ReferenceEquals(inner, cast.Expression))
                return SyntaxFactory.CastExpression(cast.Type, inner);
        }
        return expr;
    }

    private static bool IsKnownDirectBmrComponent(string name) => name is
        "SimpleAOEs" or "SimpleAOEGroups" or "SimpleAOEGroupsByTimewindow" or "ProximityAOEs"
        or "ChargeAOEs" or "SimpleChargeAOEGroups" or "CastLineOfSightAOE"
        or "SpreadFromCastTargets" or "SpreadFromIcon" or "StackWithCastTargets" or "DonutStack"
        or "StackWithIcon" or "LineStack" or "BaitAwayCast" or "BaitAwayChargeCast"
        or "BaitAwayIcon" or "BaitAwayIconMulti" or "BaitAwayTethers" or "BaitAwayChargeTether"
        or "CastSharedTankbuster" or "IconSharedTankbuster" or "Cleave"
        or "SimpleKnockbacks" or "SimpleKnockbackGroups" or "CastGaze" or "CastGazes"
        or "CastTowers" or "CastTowersOpenWorld" or "CastTwister"
        or "Voidzone" or "VoidzoneAtCastTarget" or "VoidzoneAtCastTargetGroup"
        or "PersistentInvertibleVoidzone" or "PersistentInvertibleVoidzoneByCast"
        or "Adds" or "AddsMulti" or "AddsPointless"
        or "StretchTetherDuo" or "StretchTetherSingle" or "InterceptTether" or "InterceptTetherAOE"
        or "InterceptTetherStatus" or "TankbusterTether" or "Chains"
        or "RaidwideCast" or "RaidwideCasts" or "RaidwideCastDelay" or "RaidwideCastsDelay"
        or "SingleTargetCast" or "SingleTargetCasts" or "SingleTargetDelayableCast"
        or "SingleTargetDelayableCasts" or "SingleTargetCastDelay" or "CastInterruptHint"
        or "Dispel" or "CleansableDebuff" or "TankSwap" or "StayMove"
        or "StatusDrivenForcedMarch" or "ActionDrivenForcedMarch" or "ThinIce"
        or "TemporaryMisdirection" or "CastHint" or "CastHints"
        or "SingleTargetInstant" or "RaidwideInstant" or "DirectionalParry"
        or "SimpleExaflare" or "StandardChasingAOEs" or "InvincibleStatus"
        or "CastWeakpoint" or "IconStackSpread" or "CastStackSpread" or "StatusStackSpread"
        or "SimpleProtean" or "BaitAwayEveryone" or "SingleTargetEventDelay"
        or "RaidwideAfterNPCYell" or "StackTogether" or "StrictUniformStackSpread"
        or "GenericWildCharge";

    private static BmrComponentSpec ParseComponent(
        ClassDeclarationSyntax cls,
        string file,
        NamespaceIndex index,
        BmrParsedModule mod)
    {
        var spec = new BmrComponentSpec
        {
            ClassName = cls.Identifier.ValueText,
            SourceFile = Path.GetFileName(file)
        };

        var (resolvedBase, baseArgs, paramBindings) = ResolveComponentBase(cls, index);
        spec.BaseTypeName = resolvedBase;

        // Check custom overrides & dangerous/special hints.
        var bodyMethods = cls.Members.OfType<MethodDeclarationSyntax>().ToList();
        var bodyText = cls.ToString();
        var hasCustomOverride = false;
        foreach (var m in bodyMethods)
        {
            var mname = m.Identifier.ValueText;
            if (mname is "DrawArenaForeground" or "DrawArenaBackground" or "AddHints" or "AddGlobalHints" or "AddMovementHints")
                continue;

            if (mname == "AddAIHints")
            {
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom AddAIHints()");
            }
            else if (mname == "Update")
            {
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom Update()");
            }
            else if (mname is "OnMapEffect")
            {
                mod.Arena.IsDynamic = true;
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom OnMapEffect()");
            }
            else if (mname is "OnCastStarted" or "OnCastFinished" or "OnEventCast" or "OnActorCreated" or "OnActorDestroyed" or "OnStatusGain" or "OnStatusLose" or "OnEventIcon" or "OnTethered" or "OnUntethered" or "OnActorEState" or "OnActorModelStateChange" or "OnActorPlayActionTimelineEvent" or "OnActorNpcYell")
            {
                hasCustomOverride = true;
            }
        }

        if (bodyText.Contains("InteractWithTarget", StringComparison.Ordinal))
        {
            mod.HasInteractWithTarget = true;
            spec.CustomReasons.Add($"{spec.ClassName}: InteractWithTarget");
            hasCustomOverride = true;
        }
        if (bodyText.Contains("Teleporters", StringComparison.Ordinal))
        {
            mod.HasTeleporters = true;
            spec.CustomReasons.Add($"{spec.ClassName}: Teleporters");
            hasCustomOverride = true;
        }
        if (bodyText.Contains("TemporaryObstacles", StringComparison.Ordinal))
        {
            mod.HasTemporaryObstacles = true;
            spec.CustomReasons.Add($"{spec.ClassName}: TemporaryObstacles");
            hasCustomOverride = true;
        }

        // Translate known BMR component base classes directly to Phase 2 components.
        var translated = TryTranslateBaseComponent(spec, baseArgs, paramBindings, cls, index, mod.ClassName);

        // If not translated directly or custom logic remains, record TODO(BMR-CUSTOM).
        if (!translated && spec.BaseTypeName is not "CastCounter" and not "CastCounterMulti" and not "BossComponent")
        {
            spec.HasCustomLogic = true;
            if (spec.CustomReasons.Count == 0)
                spec.CustomReasons.Add($"{spec.ClassName}: untranslated component '{spec.BaseTypeName}'");
        }
        else if (spec.BaseTypeName is "BossComponent" or "GenericAOEs" or "GenericKnockback" or "GenericTowers" or "GenericBaitAway" or "GenericLineOfSightAOE" or "UniformStackSpread" or "GenericStackSpread" or "GenericGaze" or "GenericRotatingAOE" or "GenericChasingAOEs" or "GenericTwister" or "InverseWildCharge" or "GenericInvincible" or "GenericProtean" or "GenericForcedMarch" or "GenericSharedTankbuster" or "GenericBaitStack" or "GenericBaitProximity")
        {
            if (spec.Emissions.Count == 0)
            {
                spec.HasCustomLogic = true;
                if (spec.CustomReasons.Count == 0)
                    spec.CustomReasons.Add($"{spec.ClassName}: custom '{spec.BaseTypeName}' subclass");
            }
        }
        else if (hasCustomOverride && spec.BaseTypeName is not "CastCounter" and not "CastCounterMulti" and not "StayMove" and not "DirectionalParry")
        {
            spec.HasCustomLogic = true;
            if (spec.CustomReasons.Count == 0)
                spec.CustomReasons.Add($"{spec.ClassName}: custom overrides on '{spec.BaseTypeName}'");
        }

        if (spec.HasCustomLogic && spec.CustomReasons.Count > 0)
        {
            foreach (var r in spec.CustomReasons)
                mod.ModuleCustomReasons.Add(r);
        }

        return spec;
    }

    private static bool TryTranslateBaseComponent(
        BmrComponentSpec spec,
        ArgumentListSyntax? args,
        Dictionary<string, ExpressionSyntax> paramBindings,
        ClassDeclarationSyntax cls,
        NamespaceIndex index,
        string moduleClass)
    {
        var a = args?.Arguments;
        var owner = spec.ClassName;

        // Helper for positional/named arg lookup (index 0 is always `module`), with base-ctor parameter binding substitution.
        ExpressionSyntax? Arg(int idx, params string[] names)
        {
            if (a is null) return null;
            foreach (var item in a.Value)
            {
                if (item.NameColon is not null)
                {
                    var n = item.NameColon.Name.Identifier.ValueText;
                    foreach (var target in names)
                    {
                        if (string.Equals(n, target, StringComparison.OrdinalIgnoreCase))
                            return SubstituteParam(item.Expression, paramBindings);
                    }
                }
            }
            if (idx < a.Value.Count && a.Value[idx].NameColon is null)
                return SubstituteParam(a.Value[idx].Expression, paramBindings);
            return null;
        }

        uint[] Aids(int idx, params string[] names)
        {
            var e = Arg(idx, names);
            if (e is null) return [];
            return EvalUIntArray(e, index, owner, moduleClass);
        }

        float Flt(int idx, float fallback, params string[] names)
        {
            var e = Arg(idx, names);
            return e is not null && TryEvalFloat(e, index, owner, out var v) && float.IsFinite(v) ? v : fallback;
        }

        int Int(int idx, int fallback, params string[] names)
        {
            var e = Arg(idx, names);
            return e is not null && TryEvalInt(e, index, owner, out var v) ? v : fallback;
        }

        bool Bool(int idx, bool fallback, params string[] names)
        {
            var e = Arg(idx, names);
            if (e is null) return fallback;
            var s = e.ToString();
            if (s.Contains("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.Contains("false", StringComparison.OrdinalIgnoreCase)) return false;
            return fallback;
        }

        BmrAoeShape Shape(int idx, params string[] names)
        {
            var e = Arg(idx, names);
            if (e is not null && TryEvalShape(e, index, owner, out var sh))
                return sh;
            return new BmrAoeShape("Circle", 5f, 0f, 0f, IsFallback: true);
        }

        switch (spec.BaseTypeName)
        {
            case "SimpleAOEs":
            case "SimpleAOEGroups":
            case "SimpleAOEGroupsByTimewindow":
            case "ProximityAOEs":
            {
                var aids = Aids(1, "aid", "aids", "actionID");
                if (aids.Length == 0) return false;
                var sh = Shape(2, "shape", "radius", "aoe");
                var maxCasts = Int(3, 0, "maxCasts");
                var riskyLeft = Flt(4, 0f, "riskyWithSecondsLeft");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SimpleAoe",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2,
                    Param3 = sh.Param3,
                    Flag1 = sh.IsCharge,
                    Flag2 = spec.BaseTypeName == "ProximityAOEs",
                    DirectionOffsetRad = sh.DirectionOffsetRad,
                    Inverted = sh.InvertForbiddenZone,
                    MaxCasts = maxCasts > 0 && maxCasts < 32 ? maxCasts : 0,
                    RiskyWithSecondsLeft = riskyLeft > 0f ? riskyLeft : 0f
                });
                return true;
            }
            case "ChargeAOEs":
            case "SimpleChargeAOEGroups":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var halfW = Flt(2, 2.5f, "halfWidth", "width");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SimpleAoe",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = "Rect",
                    Param1 = 20f,
                    Param2 = halfW,
                    Flag1 = true
                });
                return true;
            }
            case "CastLineOfSightAOE":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var maxR = Flt(2, 30f, "maxRange");
                var rect = Bool(4, false, "rect");
                var blockers = ExtractBlockerOids(cls, index);
                if (blockers.Length == 0)
                {
                    spec.HasCustomLogic = true;
                    spec.CustomReasons.Add($"{spec.ClassName}: CastLineOfSightAOE blocker OIDs could not be resolved statically");
                }
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "LineOfSight",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    DataIds = blockers,
                    Param1 = maxR,
                    Flag1 = rect
                });
                return true;
            }
            case "SpreadFromCastTargets":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var radius = Flt(2, 5f, "radius");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SpreadFromCast",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = radius
                });
                return true;
            }
            case "SpreadFromIcon":
            {
                var icons = Aids(1, "spreadIcon", "iconID", "icon");
                var aids = Aids(2, "aid");
                var radius = Flt(3, 5f, "radius");
                var delay = Flt(4, 5f, "activationDelay");
                if (icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SpreadFromIcon",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = radius,
                    DurationSec = delay > 0.5f ? delay : 5f
                });
                return true;
            }
            case "StackWithCastTargets":
            case "DonutStack":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var outer = Flt(2, 6f, "radius", "outerRadius");
                var isDonut = spec.BaseTypeName == "DonutStack";
                var inner = isDonut ? Flt(3, 4f, "innerRadius") : 0f;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StackWithCast",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = outer,
                    Param2 = inner,
                    Flag1 = isDonut
                });
                return true;
            }
            case "StackWithIcon":
            {
                var icons = Aids(1, "stackIcon", "iconID", "icon");
                var aids = Aids(2, "aid");
                var radius = Flt(3, 6f, "radius");
                var delay = Flt(4, 5f, "activationDelay");
                if (icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StackWithIcon",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = radius,
                    DurationSec = delay > 0.5f ? delay : 5f
                });
                return true;
            }
            case "IconStackSpread":
            {
                // (module, stackIcon, spreadIcon, stackAID, spreadAID, stackRadius, spreadRadius, activationDelay, ...)
                var stackIcons = Aids(1, "stackIcon");
                var spreadIcons = Aids(2, "spreadIcon");
                var stackAids = Aids(3, "stackAID");
                var spreadAids = Aids(4, "spreadAID");
                var stackR = Flt(5, 6f, "stackRadius");
                var spreadR = Flt(6, 5f, "spreadRadius");
                var delay = Flt(7, 5f, "activationDelay");
                var emitted = false;
                if (stackIcons.Length > 0)
                {
                    spec.Emissions.Add(new BmrEmission
                    {
                        Kind = "StackWithIcon",
                        SourceComponent = spec.ClassName,
                        IconIds = stackIcons,
                        ActionIds = stackAids,
                        Param1 = stackR,
                        DurationSec = delay > 0.5f ? delay : 5f
                    });
                    emitted = true;
                }
                if (spreadIcons.Length > 0)
                {
                    spec.Emissions.Add(new BmrEmission
                    {
                        Kind = "SpreadFromIcon",
                        SourceComponent = spec.ClassName,
                        IconIds = spreadIcons,
                        ActionIds = spreadAids,
                        Param1 = spreadR,
                        DurationSec = delay > 0.5f ? delay : 5f
                    });
                    emitted = true;
                }
                return emitted;
            }
            case "CastStackSpread":
            {
                // (module, stackAID, spreadAID, stackRadius, spreadRadius, ...)
                var stackAids = Aids(1, "stackAID");
                var spreadAids = Aids(2, "spreadAID");
                var stackR = Flt(3, 6f, "stackRadius");
                var spreadR = Flt(4, 5f, "spreadRadius");
                var emitted = false;
                if (stackAids.Length > 0)
                {
                    spec.Emissions.Add(new BmrEmission
                    {
                        Kind = "StackWithCast",
                        SourceComponent = spec.ClassName,
                        ActionIds = stackAids,
                        Param1 = stackR
                    });
                    emitted = true;
                }
                if (spreadAids.Length > 0)
                {
                    spec.Emissions.Add(new BmrEmission
                    {
                        Kind = "SpreadFromCast",
                        SourceComponent = spec.ClassName,
                        ActionIds = spreadAids,
                        Param1 = spreadR
                    });
                    emitted = true;
                }
                return emitted;
            }
            case "StatusStackSpread":
            {
                // (module, stackSid, spreadSid, stackRadius, spreadRadius, ...)
                var stackSids = Aids(1, "stackSid");
                var spreadSids = Aids(2, "spreadSid");
                var stackR = Flt(3, 6f, "stackRadius");
                var spreadR = Flt(4, 5f, "spreadRadius");
                var emitted = false;
                if (stackSids.Length > 0)
                {
                    spec.Emissions.Add(new BmrEmission
                    {
                        Kind = "StackTogether",
                        SourceComponent = spec.ClassName,
                        StatusIds = stackSids,
                        Param1 = stackR,
                        DurationSec = 5f
                    });
                    emitted = true;
                }
                if (spreadSids.Length > 0)
                {
                    spec.Emissions.Add(new BmrEmission
                    {
                        Kind = "SpreadFromStatus",
                        SourceComponent = spec.ClassName,
                        StatusIds = spreadSids,
                        Param1 = spreadR,
                        DurationSec = 5f
                    });
                    emitted = true;
                }
                return emitted;
            }
            case "StackTogether":
            {
                // (module, iconId, activationDelay, radius = 3f)
                var icons = Aids(1, "iconId", "icon");
                var delay = Flt(2, 5f, "activationDelay");
                var r = Flt(3, 3f, "radius");
                if (icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StackTogether",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    Param1 = MathF.Max(1f, r),
                    DurationSec = MathF.Max(0.5f, delay)
                });
                return true;
            }
            case "StrictUniformStackSpread":
            {
                var triggerAids = ExtractAidReferences(cls, index);
                var stackR = Flt(1, 6f, "stackRadius");
                var spreadR = Flt(2, 5f, "spreadRadius");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StrictStackSpread",
                    SourceComponent = spec.ClassName,
                    ActionIds = triggerAids.Length > 0 ? [triggerAids[0]] : [],
                    Param1 = MathF.Max(0.5f, MathF.Min(stackR, spreadR)),
                    DurationSec = 6f
                });
                return true;
            }
            case "GenericWildCharge":
            {
                // (module, halfWidth, aid = default, fixedLength = default)
                var halfW = Flt(1, 3f, "halfWidth");
                var aids = Aids(2, "aid");
                var len = Flt(3, 50f, "fixedLength");
                if (aids.Length == 0)
                    aids = ExtractAidReferences(cls, index);
                if (aids.Length == 0) return false;
                var roles = ExtractWildChargeRoles(cls);
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "WildCharge",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = MathF.Max(1f, halfW),
                    Param2 = len > 0f ? MathF.Max(5f, len) : 50f,
                    WildChargeRoles = roles
                });
                return true;
            }
            case "LineStack":
            {
                var icons = Aids(1, "iconID", "icon");
                var markerAid = Arg(1, "aidMarker") is { } m ? EvalUIntArray(m, index, owner, moduleClass) : [];
                var aids = Aids(2, "aid", "aidResolve");
                var delay = Flt(3, 6.2f, "activationDelay");
                var range = Flt(4, 50f, "range");
                var halfW = Flt(5, 2.5f, "halfWidth");
                if (aids.Length == 0 && icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "LineStack",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    SecondaryActionIds = markerAid,
                    Param1 = range,
                    Param2 = halfW,
                    DurationSec = delay > 0.5f ? delay : 6.2f
                });
                return true;
            }
            case "BaitAwayCast":
            case "BaitAwayChargeCast":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var sh = Shape(2, "shape", "radius", "halfWidth");
                var isTb = Bool(3, false, "tankbuster");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = spec.BaseTypeName == "BaitAwayChargeCast" ? "Rect" : sh.Kind,
                    Param1 = spec.BaseTypeName == "BaitAwayChargeCast" ? 20f : sh.Param1,
                    Param2 = spec.BaseTypeName == "BaitAwayChargeCast" ? Flt(2, 2.5f, "halfWidth") : sh.Param2,
                    Flag1 = isTb
                });
                return true;
            }
            case "BaitAwayIcon":
            case "BaitAwayIconMulti":
            {
                var sh = Shape(1, "shape", "radius");
                var icons = Aids(2, "iconID", "icon");
                var aids = Aids(3, "aid", "aids");
                var isTb = Bool(7, false, "tankbuster");
                var centerAtTarget = Bool(5, false, "centerAtTarget");
                var delay = Flt(4, 5.1f, "activationDelay");
                if (icons.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    IconIds = icons,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2,
                    DurationSec = delay > 0.5f ? delay : 5.1f,
                    Flag1 = isTb,
                    Flag2 = centerAtTarget
                });
                return true;
            }
            case "BaitAwayEveryone":
            {
                // (module, source, shape, aid)
                var sh = Shape(2, "shape");
                var aids = Aids(3, "aid");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2
                });
                return true;
            }
            case "SimpleProtean":
            {
                // (module, aid, shape)
                var aids = Aids(1, "aid");
                var sh = Shape(2, "shape");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2,
                    Flag3 = true
                });
                return true;
            }
            case "BaitAwayTethers":
            case "BaitAwayChargeTether":
            {
                var sh = Shape(1, "shape", "radius");
                var tethers = Aids(2, "tetherID", "tether");
                var aids = Aids(3, "aid");
                if (tethers.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    TetherIds = tethers,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2
                });
                return true;
            }
            case "SimpleExaflare":
            {
                // (module, shape, aidFirst, aidRest, distance, timeToMove, explosionsLeft, maxShownExplosions, castEvent)
                var sh = Shape(1, "shape");
                var firstAids = Aids(2, "aidFirst");
                var restAids = Aids(3, "aidRest");
                var dist = Flt(4, 6f, "distance");
                var interval = Flt(5, 1.5f, "timeToMove");
                var total = Int(6, 5, "explosionsLeft");
                var castEvent = Bool(8, false, "castEvent");
                if (firstAids.Length == 0 && restAids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Exaflare",
                    SourceComponent = spec.ClassName,
                    ActionIds = firstAids,
                    SecondaryActionIds = restAids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2,
                    Param3 = sh.Param3,
                    DelaySec = MathF.Max(0.5f, dist),
                    IntervalSec = MathF.Max(0.2f, interval),
                    NumHits = Math.Clamp(total, 1, 12),
                    Flag1 = castEvent
                });
                return true;
            }
            case "StandardChasingAOEs":
            {
                // (module, shape, actionFirst, actionRest, moveDistance, secondsBetweenActivations, maxCasts, resetTargets, icon, activationDelay)
                var sh = Shape(1, "shape");
                var firstAids = Aids(2, "actionFirst");
                var restAids = Aids(3, "actionRest");
                var moveDist = Flt(4, 0f, "moveDistance");
                var interval = Flt(5, 1.2f, "secondsBetweenActivations");
                var numHits = Int(6, 4, "maxCasts");
                var icons = Aids(8, "icon");
                var initDelay = Flt(9, 0f, "activationDelay");
                if (firstAids.Length == 0 && restAids.Length == 0 && icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "ChasingAoe",
                    SourceComponent = spec.ClassName,
                    ActionIds = firstAids,
                    SecondaryActionIds = restAids,
                    IconIds = icons,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2,
                    DelaySec = MathF.Max(0f, initDelay),
                    IntervalSec = MathF.Max(0.2f, interval),
                    NumHits = Math.Clamp(numHits, 1, 16),
                    MinDistance = MathF.Max(0f, moveDist)
                });
                return true;
            }
            case "CastSharedTankbuster":
            {
                var aids = Aids(1, "aid");
                var r = Flt(2, 5f, "radius");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SharedTankbuster",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "IconSharedTankbuster":
            {
                var icons = Aids(1, "iconID", "icon");
                var aids = Aids(2, "aid");
                var r = Flt(3, 5f, "radius");
                if (icons.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SharedTankbuster",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "Cleave":
            {
                // (module, aid, shape, enemyOID, activeForUntargetable, originAtTarget, activeWhileCasting)
                var aids = Aids(1, "aid");
                var sh = Shape(2, "shape", "radius");
                var enemyOids = Aids(3, "enemyOID");
                var originAtTarget = Bool(5, false, "originAtTarget");
                var activeWhileCasting = Bool(6, true, "activeWhileCasting");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Cleave",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    DataIds = enemyOids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2,
                    OriginAtTarget = originAtTarget,
                    Flag1 = activeWhileCasting
                });
                return true;
            }
            case "SimpleKnockbacks":
            case "SimpleKnockbackGroups":
            {
                // (module, aid, distance, ignoreImmunes, maxCasts, shape, kind, minDistance, minDistanceBetweenHitboxes, stopAtWall, stopAfterWall)
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var dist = Flt(2, 12f, "distance");
                var ignoreImm = Bool(3, false, "ignoreImmunes");
                BmrAoeShape scopeSh = default;
                var hasScopeShape = Arg(5, "shape") is { } sExpr && TryEvalShape(sExpr, index, owner, out scopeSh) && !scopeSh.IsFallback;
                var kindTxt = Arg(6, "kind")?.ToString() ?? string.Empty;
                var isDrawIn = kindTxt.Contains("TowardsOrigin", StringComparison.Ordinal) || kindTxt.Contains("DirBackward", StringComparison.Ordinal);
                var isDir = kindTxt.Contains("Dir", StringComparison.Ordinal);
                var minDist = Flt(7, 0f, "minDistance");
                var stopAtWall = Bool(9, false, "stopAtWall");
                var stopAfterWall = Bool(10, false, "stopAfterWall");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Knockback",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = MathF.Max(0.5f, dist),
                    Flag1 = !isDir,
                    Flag2 = ignoreImm,
                    Flag3 = isDrawIn,
                    StopAtWall = stopAtWall,
                    StopAfterWall = stopAfterWall,
                    MinDistance = MathF.Max(0f, minDist),
                    Shape2 = hasScopeShape ? scopeSh.Kind : string.Empty,
                    Param1B = hasScopeShape ? scopeSh.Param1 : 0f,
                    Param2B = hasScopeShape ? scopeSh.Param2 : 0f
                });
                return true;
            }
            case "CastGaze":
            case "CastGazes":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var inverted = Bool(2, false, "inverted");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Gaze",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Flag1 = inverted
                });
                return true;
            }
            case "CastWeakpoint":
            {
                // (module, aid, shape, statusForward, statusBackward, statusLeft, statusRight, ...)
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var forwardOff = 0f;
                var fwdSids = Aids(3, "statusForward");
                var bwdSids = Aids(4, "statusBackward");
                if (fwdSids.Length == 0 && bwdSids.Length > 0)
                    forwardOff = MathF.PI;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Gaze",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Flag1 = true,
                    ForwardOffsetRad = forwardOff
                });
                return true;
            }
            case "CastTowers":
            case "CastTowersOpenWorld":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var r = Flt(2, 3f, "radius");
                var minS = Int(3, 1, "minSoakers");
                var maxS = Int(4, 1, "maxSoakers");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Tower",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r,
                    IntParam1 = Math.Max(1, minS),
                    IntParam2 = Math.Max(1, maxS)
                });
                return true;
            }
            case "CastTwister":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var r = Flt(2, 2f, "radius");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Twister",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "Voidzone":
            case "VoidzoneAtCastTarget":
            case "VoidzoneAtCastTargetGroup":
            case "PersistentInvertibleVoidzone":
            case "PersistentInvertibleVoidzoneByCast":
            {
                var r = Flt(1, 3f, "radius");
                var aids = spec.BaseTypeName.Contains("Cast", StringComparison.Ordinal) ? Aids(2, "aid", "aids") : [];
                var oids = ExtractOidReferences(cls, index);
                var moveHintLen = Flt(3, 0f, "moveHintLength");
                var inverted = spec.BaseTypeName.Contains("Invertible", StringComparison.Ordinal);
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Voidzone",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    DataIds = oids,
                    Param1 = MathF.Max(0.5f, r),
                    MoveHintLength = MathF.Max(0f, moveHintLen),
                    Inverted = inverted
                });
                return true;
            }
            case "Adds":
            case "AddsMulti":
            {
                var oids = Aids(1, "oid", "oids");
                if (oids.Length == 0)
                    oids = ExtractOidReferences(cls, index);
                if (oids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Adds",
                    SourceComponent = spec.ClassName,
                    DataIds = oids,
                    IntParam1 = 10,
                    Flag1 = false
                });
                return true;
            }
            case "AddsPointless":
            {
                var oids = Aids(1, "oid", "oids");
                if (oids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Adds",
                    SourceComponent = spec.ClassName,
                    DataIds = oids,
                    IntParam1 = -1,
                    Flag1 = true
                });
                return true;
            }
            case "InvincibleStatus":
            {
                var sids = Aids(1, "statusId", "sid");
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    StatusIds = sids,
                    Hints = sids.Select(id => new BmrHintEntry("Mitigation", 0u, id, 2, "invincible")).ToList()
                });
                return true;
            }
            case "StretchTetherDuo":
            case "StretchTetherSingle":
            case "InterceptTether":
            case "InterceptTetherAOE":
            case "InterceptTetherStatus":
            case "TankbusterTether":
            case "Chains":
            {
                var tethers = Aids(1, "tetherID", "tether", "aid");
                var kind = spec.BaseTypeName == "Chains" ? "Chains"
                    : spec.BaseTypeName.StartsWith("Stretch", StringComparison.Ordinal) ? "StretchTether"
                    : "InterceptTether";
                var dist = Flt(2, 20f, "length", "distance", "minimumDistance", "chainLength");
                var spreadChains = spec.BaseTypeName != "Chains" || Bool(4, true, "spreadChains");
                if (tethers.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Tether",
                    SourceComponent = spec.ClassName,
                    TetherIds = tethers,
                    StringParam = kind,
                    Param1 = MathF.Max(2f, dist),
                    SpreadChains = spreadChains
                });
                return true;
            }
            case "RaidwideCast":
            case "RaidwideCasts":
            case "RaidwideCastDelay":
            case "RaidwideCastsDelay":
            case "RaidwideAfterNPCYell":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("Raidwide", id, 0u, 3, "raidwide")).ToList()
                });
                return true;
            }
            case "SingleTargetCast":
            case "SingleTargetCasts":
            case "SingleTargetDelayableCast":
            case "SingleTargetDelayableCasts":
            case "SingleTargetCastDelay":
            case "SingleTargetEventDelay":
            {
                var aids = spec.BaseTypeName == "SingleTargetEventDelay"
                    ? Aids(2, "actionAOE", "aid")
                    : Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("TankBuster", id, 0u, 4, "tankbuster")).ToList()
                });
                return true;
            }
            case "CastInterruptHint":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("Interrupt", id, 0u, 4, "interrupt")).ToList()
                });
                return true;
            }
            case "Dispel":
            {
                var sids = Aids(1, "sid", "statusID");
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = sids.Select(id => new BmrHintEntry("Dispel", 0u, id, 3, "dispel")).ToList()
                });
                return true;
            }
            case "CleansableDebuff":
            {
                var sids = Aids(1, "sid", "statusID");
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = sids.Select(id => new BmrHintEntry("Cleanse", 0u, id, 4, "cleanse")).ToList()
                });
                return true;
            }
            case "TankSwap":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("TankSwap", id, 0u, 5, "tank_swap")).ToList()
                });
                return true;
            }
            case "StayMove":
            {
                var pairs = BmrFactExtractor.ExtractStayMovePairs(cls, index);
                if (pairs.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StayMove",
                    SourceComponent = spec.ClassName,
                    StatusIds = pairs.Select(p => p.StatusId).ToArray(),
                    StayMovePairs = pairs
                });
                return true;
            }
            case "StatusDrivenForcedMarch":
            {
                // BMR duration is in seconds; movement speed is 6 yalms/s (fix 6x unit bug).
                var durationSec = Flt(1, 2f, "duration");
                var distanceYalms = MathF.Max(4f, durationSec * 6f);
                var fwd = Aids(2, "statusForward");
                var bwd = Aids(3, "statusBackward");
                var lft = Aids(4, "statusLeft");
                var rgt = Aids(5, "statusRight");
                if (fwd.Length == 0 && bwd.Length == 0 && lft.Length == 0 && rgt.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "ForcedMarch",
                    SourceComponent = spec.ClassName,
                    StatusIds =
                    [
                        fwd.Length > 0 ? fwd[0] : 0u,
                        bwd.Length > 0 ? bwd[0] : 0u,
                        lft.Length > 0 ? lft[0] : 0u,
                        rgt.Length > 0 ? rgt[0] : 0u
                    ],
                    Param1 = distanceYalms,
                    StopAtWall = Bool(8, false, "stopAtWall"),
                    StopAfterWall = Bool(9, false, "stopAfterWall")
                });
                return true;
            }
            case "ActionDrivenForcedMarch":
            {
                // (module, aid, duration, rotation, actioneffectdelay, statusForced = 5174u, ...)
                var durationSec = Flt(2, 2f, "duration");
                var distanceYalms = MathF.Max(4f, durationSec * 6f);
                var statusForced = Aids(5, "statusForced");
                var sid = statusForced.Length > 0 ? statusForced[0] : 5174u;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "ForcedMarch",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sid, 0u, 0u, 0u],
                    Param1 = distanceYalms
                });
                return true;
            }
            case "ThinIce":
            {
                // BMR ctor: (module, distance, createforbiddenzones = false, statusID = 911u, stopAtWall = false, stopAfterWall = false)
                var explicitSid = Aids(3, "statusID");
                var sids = explicitSid.Length > 0 ? explicitSid : ExtractSidReferences(cls, index);
                var sid = sids.Length > 0 ? sids[0] : DefaultThinIceSid;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "ThinIce",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sid],
                    Param1 = Flt(1, 10f, "distance"),
                    Flag1 = Bool(2, false, "createforbiddenzones"),
                    StopAtWall = Bool(4, false, "stopAtWall")
                });
                return true;
            }
            case "TemporaryMisdirection":
            {
                var sids = ExtractSidReferences(cls, index);
                var sid = sids.FirstOrDefault(s => s is 1422u or 2652u or 2936u or 3694u or 3909u);
                if (sid == 0u) sid = 1422u;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Misdirection",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sid]
                });
                return true;
            }
            case "CastHint":
            case "CastHints":
            case "SingleTargetInstant":
            case "RaidwideInstant":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var hintText = Arg(2, "hint")?.ToString() ?? string.Empty;
                var kind = spec.BaseTypeName switch
                {
                    "SingleTargetInstant" => "TankBuster",
                    "RaidwideInstant" => "Raidwide",
                    _ when hintText.Contains("Raidwide", StringComparison.OrdinalIgnoreCase) => "Raidwide",
                    _ when hintText.Contains("Tankbuster", StringComparison.OrdinalIgnoreCase) => "TankBuster",
                    _ when hintText.Contains("Interrupt", StringComparison.OrdinalIgnoreCase) => "Interrupt",
                    _ => "Mitigation"
                };
                var code = kind.ToLowerInvariant();
                var sev = kind is "TankBuster" or "Interrupt" ? (byte)4 : (byte)3;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry(kind, id, 0u, sev, code)).ToList()
                });
                return true;
            }
            case "DirectionalParry":
            {
                var sids = ExtractSidReferences(cls, index);
                var sid = sids.Length > 0 ? sids[0] : DefaultDirectionalParrySid;
                var hasPredict = cls.ToString().Contains("PredictParrySide", StringComparison.Ordinal);
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "DirectionalParry",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sid],
                    Flag1 = hasPredict
                });
                return true;
            }
            default:
                return false;
        }
    }

    private static uint[] ExtractAidReferences(SyntaxNode node, NamespaceIndex index)
    {
        var list = new List<uint>();
        CollectEnumRefs(node, "AID", index, list);
        return list.Distinct().Where(id => id != 0u).ToArray();
    }

    private static (int Slot, string Role)[] ExtractWildChargeRoles(ClassDeclarationSyntax cls)
    {
        var text = cls.ToString();
        if (!text.Contains("PlayerRole.", StringComparison.Ordinal))
            return [];
        var roles = new List<(int, string)>();
        var slot = 0;
        foreach (var ma in cls.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (ma.Expression.ToString().EndsWith("PlayerRole", StringComparison.Ordinal) && slot < 8)
            {
                var rName = ma.Name.Identifier.ValueText;
                if (rName is "Ignore" or "Target" or "TargetNotFirst" or "Share" or "ShareNotFirst" or "Avoid")
                    roles.Add((slot++, rName));
            }
        }
        return roles.ToArray();
    }
}
